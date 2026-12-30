"""Measure the Windows engine used by the Rust window, using disposable profiles."""
import argparse
import os
from pathlib import Path
from statistics import median
import struct
import subprocess
import time


def measure(engine, directory, label, map_id, split, mode, room, frames, fallback, baseline):
    env = dict(os.environ)
    if fallback:
        env["DEAD_SIGNAL_SHOOTER_FORCE_FAILURE"] = "1"
    with subprocess.Popen(
        [engine, "--lite-rust-engine", directory / label],
        stdin=subprocess.PIPE, stdout=subprocess.PIPE, env=env,
        creationflags=subprocess.CREATE_NO_WINDOW,
    ) as process:
        def call(*words, expected=0):
            process.stdin.write(struct.pack("<4i", *words))
            process.stdin.flush()
            if expected:
                data = process.stdout.read(expected)
                if len(data) != expected:
                    raise RuntimeError(f"{label}: engine stopped responding")
                return data

        pixels = bytearray(960 * 564 * 4)

        def frame():
            header = call(1, 0, 0, 0, expected=32)
            if header[:4] != b"DHF1" or process.stdout.readinto(pixels) != len(pixels):
                raise RuntimeError(f"{label}: incomplete game frame")

        def fixture(action, value=0):
            data = call(90, action, value, 0, expected=32)
            if data[:4] != b"DHT1":
                raise RuntimeError(f"{label}: missing fixture response")
            return data

        try:
            frame()
            fixture(1 if split else mode, map_id)
            if split:
                fixture(3)
                for pad in (10, 11):
                    call(pad, -2147483648, 0, 0)
                fixture(5, mode - 1)
            if room is not None:
                fixture(7, room)
            samples = []
            for i in range(frames):
                if split:
                    for pad in (10, 11):
                        stick = (14000 if pad == 10 else -9000) * (-1 if i // 16 % 2 else 1)
                        call(pad, -2147483648, 0, stick & 0xffff)
                else:
                    call(6, (500 if i // 16 % 2 == 0 else -500), 0, 0)
                start = time.perf_counter()
                frame()
                samples.append((time.perf_counter() - start) * 1000)
            state = fixture(0)
            if not state[4] or state[8] != (mode == 2) or state[12] != map_id or bool(state[28] & 2) != split:
                raise AssertionError(f"{label}: wrong gameplay state")
            if not baseline and bool(state[28] & 16) == fallback:
                raise AssertionError(f"{label}: wrong renderer")
            rgb = [tuple(pixels[i:i + 3]) for i in range(0, len(pixels), 388)]
            if len(set(rgb)) < 80:
                raise AssertionError(f"{label}: framebuffer was blank or lost detail")
            fixture(6)
            if not baseline and not fallback:
                fixture(4)
                frame()
                if not fixture(0)[28] & 1:
                    raise AssertionError(f"{label}: could not reach After Action")
            steady = sorted(samples[min(5, frames // 2):])
            print(f"{label}: first={samples[0]:.2f}ms median={median(steady):.2f}ms "
                  f"p95={steady[int((len(steady)-1)*.95)]:.2f}ms max={max(steady):.2f}ms",
                  flush=True)
        finally:
            if process.poll() is None:
                call(0, 0, 0, 0)
            if process.wait(timeout=25) != 0:
                raise RuntimeError(f"{label}: unclean exit")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--baseline", action="store_true")
    parser.add_argument("--frames", type=int, default=75)
    args = parser.parse_args()
    args.directory.mkdir()
    for name, map_id in [("colditz", 1), ("bunker", 0)]:
        for split in (False, True):
            label = name + ("-split" if split else "-solo")
            measure(args.engine, args.directory, label, map_id, split, 1, None,
                    args.frames, False, args.baseline)
    if not args.baseline:
        for split in (False, True):
            label = "colditz-interior-" + ("split" if split else "solo")
            measure(args.engine, args.directory, label, 1, split, 2, 0,
                    args.frames, False, False)
        measure(args.engine, args.directory, "colditz-forced-fallback", 1, False, 1,
                None, 10, True, False)


if __name__ == "__main__":
    main()
