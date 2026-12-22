"""Check a missing project on an isolated desktop using only our own process."""

import argparse
import ctypes as c
from ctypes import wintypes as w
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import time
import uuid


class StartupInfo(c.Structure):
    _fields_ = [("cb", w.DWORD), ("lpReserved", w.LPWSTR), ("lpDesktop", w.LPWSTR),
                ("lpTitle", w.LPWSTR), ("dwX", w.DWORD), ("dwY", w.DWORD), ("dwXSize", w.DWORD),
                ("dwYSize", w.DWORD), ("dwXCountChars", w.DWORD), ("dwYCountChars", w.DWORD),
                ("dwFillAttribute", w.DWORD), ("dwFlags", w.DWORD), ("wShowWindow", w.WORD),
                ("cbReserved2", w.WORD), ("lpReserved2", c.POINTER(w.BYTE)), ("hStdInput", w.HANDLE),
                ("hStdOutput", w.HANDLE), ("hStdError", w.HANDLE)]


class ProcessInfo(c.Structure):
    _fields_ = [("hProcess", w.HANDLE), ("hThread", w.HANDLE), ("dwProcessId", w.DWORD), ("dwThreadId", w.DWORD)]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    args = parser.parse_args()
    package, out = args.package.resolve(), args.evidence.resolve()
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    manifest = package / "package-manifest.json"
    files = {f["path"]: f["sha256"].upper() for f in json.loads(manifest.read_text(encoding="utf-8-sig"))["files"]}
    if sha(package / "LuoPlayer.exe") != files["LuoPlayer.exe"]:
        raise ValueError("Launcher changed")
    manifest_hash = sha(manifest)
    missing = out / "缺失 项目.luoproject"
    user = c.WinDLL("user32", use_last_error=True)
    kernel = c.WinDLL("kernel32", use_last_error=True)
    callback = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
    user.CreateDesktopW.argtypes = [w.LPCWSTR, c.c_void_p, c.c_void_p, w.DWORD, w.DWORD, c.c_void_p]
    user.CreateDesktopW.restype = w.HANDLE
    user.EnumDesktopWindows.argtypes = [w.HANDLE, callback, w.LPARAM]
    user.GetWindowThreadProcessId.argtypes = [w.HWND, c.POINTER(w.DWORD)]
    user.GetWindowTextW.argtypes = [w.HWND, w.LPWSTR, c.c_int]
    user.PostMessageW.argtypes = [w.HWND, w.UINT, w.WPARAM, w.LPARAM]
    kernel.CreateProcessW.argtypes = [w.LPCWSTR, w.LPWSTR, c.c_void_p, c.c_void_p, w.BOOL, w.DWORD,
                                     c.c_void_p, w.LPCWSTR, c.POINTER(StartupInfo), c.POINTER(ProcessInfo)]
    kernel.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
    kernel.GetExitCodeProcess.argtypes = [w.HANDLE, c.POINTER(w.DWORD)]
    kernel.TerminateProcess.argtypes = [w.HANDLE, w.UINT]
    kernel.CloseHandle.argtypes = [w.HANDLE]
    user.CloseDesktop.argtypes = [w.HANDLE]
    name = "LuoLauncherRecovery_" + uuid.uuid4().hex
    desktop = user.CreateDesktopW(name, None, None, 0, 0x01ff, None)
    if not desktop:
        raise c.WinError(c.get_last_error())
    info = ProcessInfo()
    events, forced, error, code = [], False, None, None

    def windows():
        found = []

        @callback
        def visit(hwnd, _):
            owner = w.DWORD()
            user.GetWindowThreadProcessId(hwnd, c.byref(owner))
            if owner.value == info.dwProcessId:
                title = c.create_unicode_buffer(256)
                user.GetWindowTextW(hwnd, title, len(title))
                found.append((hwnd, title.value))
            return True

        user.EnumDesktopWindows(desktop, visit, 0)
        return found

    def wait_title(title):
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            if kernel.WaitForSingleObject(info.hProcess, 0) != 258:
                raise RuntimeError("Process exited while waiting for " + title)
            for hwnd, text in windows():
                if text == title:
                    events.append(text)
                    return hwnd
            time.sleep(.05)
        raise TimeoutError("Window not found: " + title)

    try:
        startup = StartupInfo()
        startup.cb, startup.lpDesktop = c.sizeof(StartupInfo), name
        command = c.create_unicode_buffer(subprocess.list2cmdline(
            [str(package / "LuoPlayer.exe"), "--project", str(missing)]))
        if not kernel.CreateProcessW(str(package / "LuoPlayer.exe"), command, None, None, False,
                                     0x08000000, None, str(package), c.byref(startup), c.byref(info)):
            raise c.WinError(c.get_last_error())
        kernel.CloseHandle(info.hThread)
        info.hThread = None
        dialog = wait_title("LuoEngine")
        if not user.PostMessageW(dialog, 0x0010, 0, 0):
            raise c.WinError(c.get_last_error())
        launcher = wait_title("LuoEngine 项目启动器")
        if not user.PostMessageW(launcher, 0x0010, 0, 0):
            raise c.WinError(c.get_last_error())
        if kernel.WaitForSingleObject(info.hProcess, 10000) != 0:
            raise TimeoutError("Launcher did not close")
        exit_code = w.DWORD()
        kernel.GetExitCodeProcess(info.hProcess, c.byref(exit_code))
        code = exit_code.value
        if code != 1:
            raise RuntimeError("Expected a failed project exit code")
    except (OSError, RuntimeError, TimeoutError) as exception:
        error = repr(exception)
    finally:
        if info.hProcess:
            if kernel.WaitForSingleObject(info.hProcess, 0) == 258:
                for hwnd, _ in windows():
                    user.PostMessageW(hwnd, 0x0010, 0, 0)
                if kernel.WaitForSingleObject(info.hProcess, 3000) != 0:
                    forced = True
                    kernel.TerminateProcess(info.hProcess, 1)
                    kernel.WaitForSingleObject(info.hProcess, 5000)
            kernel.CloseHandle(info.hProcess)
        if info.hThread:
            kernel.CloseHandle(info.hThread)
        user.CloseDesktop(desktop)
    passed = error is None and not forced and code == 1 and sha(manifest) == manifest_hash
    result = {"passed": passed, "events": events, "exitCode": code, "forcedCleanup": forced, "error": error,
              "manifestSha256": manifest_hash, "scope": "Private desktop, own process only"}
    (out / "result.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(result, ensure_ascii=True))
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
