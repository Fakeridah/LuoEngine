"""Audit the Windows x64 PE import closure of the engine's native entry points.

This is a static check. It cannot discover LoadLibrary/PInvoke calls, drivers,
managed assembly resolution, or prove that the target OS supports each API.
"""
import argparse
import json
from pathlib import Path
import struct
import sys


# OS-provided libraries on supported Windows 10/11 installations.
# VC++ redistributables and .NET runtime libraries must be supplied by the package.
SYSTEM_DLLS = frozenset("""
advapi32.dll bcrypt.dll bcryptprimitives.dll cabinet.dll cfgmgr32.dll
comctl32.dll comdlg32.dll combase.dll crypt32.dll cryptbase.dll cryptnet.dll
cryptui.dll d2d1.dll d3d9.dll d3d11.dll d3d12.dll d3dcompiler_47.dll
dbghelp.dll devobj.dll dhcpcsvc.dll dnsapi.dll dsound.dll dwmapi.dll
dwrite.dll dxgi.dll gdi32.dll gdi32full.dll hid.dll imm32.dll iphlpapi.dll
kernel32.dll kernelbase.dll mpr.dll msvcrt.dll ncrypt.dll netapi32.dll
normaliz.dll ntdll.dll ole32.dll oleacc.dll oleaut32.dll opengl32.dll
powrprof.dll profapi.dll propsys.dll psapi.dll rpcrt4.dll secur32.dll
setupapi.dll shell32.dll shcore.dll shlwapi.dll sspicli.dll ucrtbase.dll
user32.dll userenv.dll usp10.dll uxtheme.dll version.dll windowscodecs.dll
winhttp.dll wininet.dll winmm.dll winspool.drv wintrust.dll ws2_32.dll
wtsapi32.dll xinput1_4.dll
""".split())


OS_FEATURE_DLLS = {
    "mfplat.dll": "Windows Media Foundation",
    "mfreadwrite.dll": "Windows Media Foundation",
}


class PEError(ValueError):
    pass


def read_pe(path):
    data = path.read_bytes()

    def unpack(fmt, offset):
        size = struct.calcsize(fmt)
        if offset < 0 or offset + size > len(data):
            raise PEError("Truncated PE structure")
        return struct.unpack_from(fmt, data, offset)

    if data[:2] != b"MZ":
        raise PEError("Missing DOS signature")
    pe, = unpack("<I", 0x3c)
    if data[pe:pe + 4] != b"PE\0\0":
        raise PEError("Missing PE signature")
    machine, sections = unpack("<HH", pe + 4)
    optional_size, = unpack("<H", pe + 20)
    optional = pe + 24
    magic, = unpack("<H", optional)
    if machine == 0x8664 and magic != 0x20b:
        raise PEError("AMD64 image must use PE32+")
    if magic == 0x20b:
        directory_start, count_offset = 112, 108
        image_base, = unpack("<Q", optional + 24)
    elif magic == 0x10b:
        directory_start, count_offset = 96, 92
        image_base, = unpack("<I", optional + 28)
    else:
        raise PEError("Unsupported optional-header magic")
    if optional_size < directory_start or optional + optional_size > len(data):
        raise PEError("Invalid optional header")
    directory_count, = unpack("<I", optional + count_offset)
    headers_size, = unpack("<I", optional + 60)
    if directory_count > (optional_size - directory_start) // 8:
        raise PEError("Data directories exceed optional header")
    section_table = optional + optional_size
    ranges = []
    for i in range(sections):
        base = section_table + i * 40
        virtual_size, virtual_address, raw_size, raw_offset = unpack("<IIII", base + 8)
        if raw_size and raw_offset + raw_size > len(data):
            raise PEError("Section exceeds file")
        ranges.append((virtual_address, max(virtual_size, raw_size), raw_offset, raw_size))

    def offset_for(rva, size):
        if rva < 0 or size < 0:
            raise PEError("Invalid RVA")
        if rva + size <= min(headers_size, len(data)):
            return rva
        for address, extent, raw, raw_size in ranges:
            if address <= rva < address + extent:
                delta = rva - address
                if delta + size <= raw_size:
                    return raw + delta
                raise PEError("RVA points to unbacked section data")
        raise PEError("Unmapped RVA")

    def name_at(rva):
        chars = bytearray()
        for i in range(260):
            offset = offset_for(rva + i, 1)
            c = data[offset]
            if c == 0:
                try:
                    name = chars.decode("ascii").lower()
                except UnicodeDecodeError as exc:
                    raise PEError("Non-ASCII dependency name") from exc
                if not name or any(c in name for c in "/\\:"):
                    raise PEError("Invalid dependency name")
                return name
            chars.append(c)
        raise PEError("Unterminated dependency name")

    def imports(index, delayed):
        if directory_count <= index:
            return []
        rva, size = unpack("<II", optional + directory_start + index * 8)
        if not rva and not size:
            return []
        if not rva or not size:
            raise PEError("Invalid import directory")
        stride = 32 if delayed else 20
        found = []
        for relative in range(0, size - stride + 1, stride):
            off = offset_for(rva + relative, stride)
            values = unpack("<" + "I" * (stride // 4), off)
            if not any(values):
                return found
            if delayed:
                attributes, name = values[:2]
                if attributes & ~1:
                    raise PEError("Unsupported delay-import attributes")
                if not attributes & 1:
                    name -= image_base
            else:
                name = values[3]
            found.append(name_at(name))
        raise PEError("Import directory has no terminator")

    return {
        "machine": machine,
        "imports": sorted(set(imports(1, False))),
        "delayImports": sorted(set(imports(13, True))),
    }


def audit(package, roots=("LuoPlayer.exe", "LuoNative.dll")):
    package = Path(package).resolve(strict=True)
    files = {}
    for path in package.iterdir():
        if path.is_file():
            key = path.name.lower()
            if key in files:
                raise PEError("Case-insensitive duplicate package filename: " + key)
            files[key] = path
    queue = [name.lower() for name in roots]
    visited, unresolved, features, errors = {}, set(), set(), []
    while queue:
        name = queue.pop()
        if name in visited:
            continue
        path = files.get(name)
        if path is None:
            errors.append("Missing root: " + name)
            visited[name] = {}
            continue
        try:
            info = read_pe(path)
            if info["machine"] != 0x8664:
                raise PEError("Expected AMD64 PE, got 0x%04x" % info["machine"])
        except (OSError, PEError) as exc:
            errors.append(name + ": " + str(exc))
            visited[name] = {}
            continue
        visited[name] = info
        for dependency in info["imports"] + info["delayImports"]:
            if dependency in files:
                if dependency not in visited:
                    queue.append(dependency)
            elif dependency in OS_FEATURE_DLLS:
                features.add((name, dependency, OS_FEATURE_DLLS[dependency]))
            elif dependency in SYSTEM_DLLS or dependency.startswith(("api-ms-win-", "ext-ms-win-")):
                continue
            else:
                unresolved.add((name, dependency))
    return {
        "status": "fail" if unresolved or errors else "conditional" if features else "pass",
        "roots": list(roots),
        "modules": dict(sorted(visited.items())),
        "unresolved": [{"from": a, "dependency": b} for a, b in sorted(unresolved)],
        "errors": errors,
        "requiredOsFeatures": [{"from": a, "dependency": b, "feature": c} for a, b, c in sorted(features)],
        "limitations": "Static PE imports only. Dynamic loading, managed assemblies, drivers and OS API availability are not verified.",
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    try:
        result = audit(args.package)
    except (OSError, PEError) as exc:
        print(str(exc), file=sys.stderr)
        return 2
    report = json.dumps(result, indent=2, ensure_ascii=False) + "\n"
    if args.output:
        args.output.write_text(report, encoding="utf-8")
    else:
        print(report, end="")
    return {"pass": 0, "fail": 1, "conditional": 3}[result["status"]]


if __name__ == "__main__":
    sys.exit(main())
