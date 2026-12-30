"""Exercise WM_CLOSE on the actual Rust main window, without focusing the desktop."""
import argparse
import ctypes as c
from ctypes import wintypes as w
from pathlib import Path
import subprocess
import time


def test(launcher, engine, fixture):
    user = c.WinDLL("user32", use_last_error=True)
    callback = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
    user.EnumWindows.argtypes = [callback, w.LPARAM]
    user.GetWindowTextW.argtypes = [w.HWND, w.LPWSTR, c.c_int]
    user.GetWindowThreadProcessId.argtypes = [w.HWND, c.POINTER(w.DWORD)]
    user.PostMessageW.argtypes = [w.HWND, w.UINT, w.WPARAM, w.LPARAM]
    with subprocess.Popen([launcher, "--test-exit-window", engine, fixture],
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE) as p:
        windows = []
        @callback
        def visit(hwnd, _):
            pid = w.DWORD()
            user.GetWindowThreadProcessId(hwnd, c.byref(pid))
            if pid.value == p.pid:
                title = c.create_unicode_buffer(256)
                user.GetWindowTextW(hwnd, title, 256)
                if title.value.startswith("Death Hand Lite ") and title.value.endswith("by Melodium House"):
                    windows.append(hwnd)
            return True
        try:
            until = time.monotonic() + 45
            while p.poll() is None and not windows and time.monotonic() < until:
                user.EnumWindows(visit, 0)
                time.sleep(.05)
            if not windows or not user.PostMessageW(windows[0], 0x0010, 0, 0):
                raise AssertionError("Did not find and close the loaded fixture window")
            out, err = p.communicate(timeout=15)
            assert not p.returncode, (p.returncode, out, err)
            assert not list(fixture.rglob("*fatal*.txt"))
        finally:
            if p.poll() is None:
                p.kill()
                p.wait()
    missing = fixture / "nonexistent-engine.exe"
    r = subprocess.run([launcher, "--test-exit-window", missing, fixture.with_name(fixture.name + "-negative")],
                       capture_output=True, timeout=45)
    assert r.returncode and b"Cannot start" in r.stderr, (r.returncode, r.stderr)
    print("Actual loaded Windows shell WM_CLOSE: clean. Missing engine: failure still reported.")


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__)
    for field in ("launcher", "engine", "new_fixture"):
        args.add_argument(field, type=Path)
    a = args.parse_args()
    test(a.launcher.resolve(strict=True), a.engine.resolve(strict=True), a.new_fixture.resolve())
