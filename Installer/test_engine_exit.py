"""Exercise the released Windows engine protocol, using an empty per-case profile folder."""
import argparse
from pathlib import Path
import struct
import subprocess
import time


def test(engine, root, route):
    save = root / route
    with subprocess.Popen([str(engine), "--lite-rust-engine", str(save)], cwd=root,
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          creationflags=subprocess.CREATE_NO_WINDOW) as p:
        def send(*nums):
            p.stdin.write(struct.pack("<4I", *nums))
            p.stdin.flush()

        def frame():
            send(1, 0, 0, 0)
            h = p.stdout.read(32)
            if h[:4] == b"DHF1":
                n = struct.unpack_from("<I", h, 12)[0]
                assert n == 960 * 564 * 4 and len(p.stdout.read(n)) == n
            return h

        def fixture(action):
            send(90, action, 0, 0)
            assert p.stdout.read(32)[:4] == b"DHT1"

        try:
            fixture(1)
            fixture(3)
            send(10, 0x80000000, 0, 0)
            for _ in range(5):
                time.sleep(.024)
                assert frame()[:4] == b"DHF1"
            if route == "host-close":
                send(0, 0, 0, 0)
            else:
                send(2, 35, 1, 0)  # End: focus last action (Exit Game).
                send(2, 35, 0, 0)
                if route == "controller":
                    send(10, 0x80001000, 0, 0)  # A invokes Exit inside OnTick.
                else:
                    send(2, 13, 1, 0)
                    send(2, 13, 0, 0)
                    send(10, 0x80000000, 0, 0)  # A queued packet after Close.
                assert frame() == b"DHE1" + bytes(28), "No clean end-of-game acknowledgement"
            assert p.wait(10) == 0, "Game engine exited nonzero"
            assert not list(save.rglob("*fatal*.txt")), "Exit produced a crash report"
        finally:
            if p.poll() is None:
                p.kill()
                p.wait()
    print(route, "clean exit", flush=True)


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("engine", type=Path)
    args.add_argument("new_test_root", type=Path)
    args.add_argument("--route", choices=["controller", "keyboard", "host-close"])
    a = args.parse_args()
    a.new_test_root.mkdir(parents=True, exist_ok=False)
    for name in [a.route] if a.route else ["controller", "keyboard", "host-close"]:
        test(a.engine.resolve(strict=True), a.new_test_root.resolve(), name)
