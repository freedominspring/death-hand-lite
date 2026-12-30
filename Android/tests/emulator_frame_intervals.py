"""Sample presented world buffers without sending any input to the active offline QA guest."""
import argparse
import json
from pathlib import Path
import subprocess
import time


def sample(args, marker, latest):
    deadline = time.monotonic() + args.timeout
    def shell(command):
        return subprocess.run([str(args.adb), "-s", args.serial, "shell", command], check=False,
                              capture_output=True, text=True, timeout=10).stdout
    while time.monotonic() < deadline:
        if (args.qa / marker).is_file():
            break
        time.sleep(0.4)
    else:
        raise TimeoutError(marker)
    layers = shell("dumpsys SurfaceFlinger --list").splitlines()
    choices = [s for s in layers if "SurfaceView[" in s and "deathhandlite/" in s and "(BLAST)" in s]
    if not choices:
        raise RuntimeError("No active game layer after " + marker)
    layer = choices[-1].strip()
    if "'" in layer:
        raise ValueError(layer)
    rows = shell("dumpsys SurfaceFlinger --latency '" + layer + "'").splitlines()
    ts = []
    for line in rows:
        fields = line.strip().split()
        if len(fields) == 3 and fields[1].isdigit():
            t = int(fields[1])
            if 0 < t < 2**63 - 1:
                ts.append(t)
    times = sorted(set(ts))
    delta = sorted((b-a)/1e6 for a,b in zip(times,times[1:]))
    if len(delta) < 30:
        raise RuntimeError(f"Insufficient actual frames at {marker}: {len(delta)}")
    result = {"marker": marker, "layer": layer, "samples": len(delta), "p50_ms":delta[len(delta)//2],
              "p95_ms":delta[int(.95*(len(delta)-1))], "maximum_ms":delta[-1],
              "method":"actual-present timestamps from the latest SurfaceFlinger history; short emulator sample"}
    (args.qa / (latest+"-emulator-pacing.json")).write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8")
    print(latest, result, flush=True)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("adb",type=Path)
    p.add_argument("qa",type=Path)
    p.add_argument("--serial", default="emulator-5574")
    p.add_argument("--timeout", type=int, default=900)
    a=p.parse_args()
    for f,key in (("03-bunker-fired.png","bunker-solo"),("07-colditz-fired.png","colditz-solo"),
                  ("peer-colditz-separated.png","colditz-split"),("peer-bunker-separated.png","bunker-split")):
        sample(a,f,key)
