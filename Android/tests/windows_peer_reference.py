"""Capture the unchanged Windows Lite engine over its existing isolated fixture protocol."""
import argparse
from pathlib import Path
import struct
import subprocess
import time


def capture(engine, root, world):
    folder = root / ("menus" if world is None else "colditz" if world else "bunker")
    if folder.exists():
        raise FileExistsError(folder)
    process = subprocess.Popen(
        [str(engine), "--lite-rust-engine", str(folder)], cwd=root,
        stdin=subprocess.PIPE, stdout=subprocess.PIPE,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )

    def send(*words):
        process.stdin.write(struct.pack("<4I", *words))
        process.stdin.flush()

    def fixture(action, value):
        send(90, action, value, 0)
        data = process.stdout.read(32)
        if len(data) != 32 or data[:4] != b"DHT1":
            raise RuntimeError(f"Invalid fixture reply: {data[:32]!r}")
        return data

    def pad(slot, up=False, forward=False):
        send(10 + slot, 0x80000000 | int(up), 0x74000000 if forward else 0, 0)

    def frames(n):
        for _ in range(n):
            time.sleep(0.021)
            send(1, 0, 0, 0)
            header = process.stdout.read(32)
            if len(header) != 32 or header[:4] != b"DHF1":
                raise RuntimeError("Incomplete Windows frame header")
            size = struct.unpack_from("<I", header, 12)[0]
            if not 1024 <= size <= 64 * 1024 * 1024 or len(process.stdout.read(size)) != size:
                raise RuntimeError("Incomplete Windows frame")

    try:
        fixture(1, world or 0)
        fixture(3, 0)
        if world is None:
            pad(0)
            frames(5)
            for slot in range(6):
                fixture(6, slot)
                # RB advances a real Windows section, with a separate release edge.
                send(10, 0x80000200, 0, 0)
                frames(5)
                pad(0)
                frames(8)
            print(f"{folder}: six menu section captures from the real Windows shell", flush=True)
            return
        pad(0)
        pad(1)
        state = fixture(5, 0)
        if not (state[4] and state[28] & 2 and state[12] == world):
            raise RuntimeError("Incorrect Windows map/seat state")
        # Let the real simulation advance through the opening wave artwork.
        frames(170)
        fixture(6, 0)
        for slot in range(2):
            pad(slot, up=True)
            frames(3)
            pad(slot)
            frames(3)
            fixture(6, slot + 1)
        pad(0, forward=True)
        frames(32)
        pad(0)
        frames(2)
        fixture(6, 3)
        print(f"{folder}: captured two seats at spawn, both shoulder switches, and separation", flush=True)
    finally:
        try:
            send(0, 0, 0, 0)
            process.stdin.close()
            process.wait(timeout=15)
        finally:
            if process.poll() is None:
                process.kill()
                process.wait()
            process.stdout.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", type=Path)
    parser.add_argument("fresh_directory", type=Path)
    parser.add_argument("--menus", action="store_true", help="capture the six actual Windows sections instead")
    args = parser.parse_args()
    args.fresh_directory.mkdir(exist_ok=False)
    for m in ((None,) if args.menus else (0, 1)):
        capture(args.engine.resolve(), args.fresh_directory.resolve(), m)
