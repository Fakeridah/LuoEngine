"""Synthetic PE fixtures and dependency-closure tests. No Windows SDK required."""
import importlib.util
from pathlib import Path
import struct
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[2] / "Tools" / "AuditNativeDependencies.py"
spec = importlib.util.spec_from_file_location("native_audit", TOOL)
audit_module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audit_module)


def fixture(import_name=None, delay_name=None, machine=0x8664, pe32=False):
    data = bytearray(0x600)
    data[:2] = b"MZ"
    struct.pack_into("<I", data, 0x3c, 0x80)
    data[0x80:0x84] = b"PE\0\0"
    optional_size = 0xe0 if pe32 else 0xf0
    struct.pack_into("<HH", data, 0x84, machine, 1)
    struct.pack_into("<H", data, 0x94, optional_size)
    opt = 0x98
    struct.pack_into("<H", data, opt, 0x10b if pe32 else 0x20b)
    if pe32:
        struct.pack_into("<I", data, opt + 28, 0x400000)
    else:
        struct.pack_into("<Q", data, opt + 24, 0x140000000)
    struct.pack_into("<I", data, opt + 60, 0x200)
    count, dirs = (92, 96) if pe32 else (108, 112)
    struct.pack_into("<I", data, opt + count, 16)
    section = opt + optional_size
    struct.pack_into("<IIII", data, section + 8, 0x400, 0x1000, 0x400, 0x200)
    if import_name:
        struct.pack_into("<II", data, opt + dirs + 8, 0x1000, 40)
        struct.pack_into("<IIIII", data, 0x200, 0, 0, 0, 0x1100, 0)
        raw = import_name.encode("ascii") + b"\0"
        data[0x300:0x300 + len(raw)] = raw
    if delay_name:
        struct.pack_into("<II", data, opt + dirs + 13 * 8, 0x1040, 64)
        name = 0x400000 + 0x1140 if pe32 else 0x1140
        struct.pack_into("<IIIIIIII", data, 0x240, 0 if pe32 else 1, name, 0, 0, 0, 0, 0, 0)
        raw = delay_name.encode("ascii") + b"\0"
        data[0x340:0x340 + len(raw)] = raw
    return data


class NativeAuditTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def put(self, name, **kwargs):
        path = self.root / name
        path.write_bytes(fixture(**kwargs))
        return path

    def test_import_and_delay_tables(self):
        path = self.put("a.dll", import_name="KERNEL32.DLL", delay_name="Local.DLL")
        info = audit_module.read_pe(path)
        self.assertEqual(info["imports"], ["kernel32.dll"])
        self.assertEqual(info["delayImports"], ["local.dll"])

    def test_legacy_delay_va(self):
        path = self.put("a.dll", delay_name="Other.dll", pe32=True, machine=0x14c)
        self.assertEqual(audit_module.read_pe(path)["delayImports"], ["other.dll"])

    def test_recursive_closure_and_system_contract(self):
        self.put("LuoPlayer.exe", import_name="LOCAL.dll")
        self.put("local.dll", delay_name="kernel32.dll")
        self.put("LuoNative.dll", import_name="api-ms-win-core-file-l1-1-0.dll")
        result = audit_module.audit(self.root)
        self.assertEqual(result["status"], "pass")
        self.assertEqual(set(result["modules"]), {"luoplayer.exe", "luonative.dll", "local.dll"})

    def test_missing_redistributable(self):
        self.put("LuoPlayer.exe")
        self.put("LuoNative.dll", delay_name="VCRUNTIME140.dll")
        result = audit_module.audit(self.root)
        self.assertEqual(result["status"], "fail")
        self.assertEqual(result["unresolved"][0]["dependency"], "vcruntime140.dll")

    def test_os_feature_is_conditional(self):
        self.put("LuoPlayer.exe")
        self.put("LuoNative.dll", import_name="mfplat.dll", delay_name="mfreadwrite.dll")
        result = audit_module.audit(self.root)
        self.assertEqual(result["status"], "conditional")
        self.assertEqual(len(result["requiredOsFeatures"]), 2)
        self.assertFalse(result["unresolved"])

    def test_amd64_requires_pe32_plus(self):
        path = self.put("a.dll", pe32=True, machine=0x8664)
        with self.assertRaises(audit_module.PEError):
            audit_module.read_pe(path)

    def test_wrong_architecture(self):
        self.put("LuoPlayer.exe")
        self.put("LuoNative.dll", machine=0x14c, pe32=True)
        result = audit_module.audit(self.root)
        self.assertEqual(result["status"], "fail")
        self.assertTrue(result["errors"])

    def test_invalid_and_truncated_pe(self):
        path = self.root / "a.dll"
        for raw in (b"", b"MZ", bytes(fixture())[:0x190]):
            path.write_bytes(raw)
            with self.assertRaises(audit_module.PEError):
                audit_module.read_pe(path)

    def test_unterminated_import_directory(self):
        path = self.put("a.dll", import_name="kernel32.dll")
        data = bytearray(path.read_bytes())
        struct.pack_into("<II", data, 0x98 + 112 + 8, 0x1000, 20)
        path.write_bytes(data)
        with self.assertRaises(audit_module.PEError):
            audit_module.read_pe(path)

    def test_unmapped_import_name(self):
        path = self.put("a.dll", import_name="kernel32.dll")
        data = bytearray(path.read_bytes())
        struct.pack_into("<I", data, 0x200 + 12, 0x9000)
        path.write_bytes(data)
        with self.assertRaises(audit_module.PEError):
            audit_module.read_pe(path)


if __name__ == "__main__":
    unittest.main(verbosity=2)
