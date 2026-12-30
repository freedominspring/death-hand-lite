"""Rebuild the original, seamless support rotor one-shot (no external samples)."""
from array import array
from math import cos, pi, sin
from pathlib import Path
import wave

rate = 22050
out = array("h")
for i in range(rate):
    phase = 2 * pi * i / rate
    beats = ((1 + cos(13 * phase + .35 * sin(4 * phase))) / 2) ** 4
    turbine = sin(151 * phase + 2.1 * sin(29 * phase))
    blade = sin(61 * phase + .85 * sin(73 * phase)) + .5 * sin(103 * phase)
    fade = min(1, i / 180, (rate - 1 - i) / 180)
    out.append(round(12000 * fade * (.12 * turbine + (.15 + .63 * beats) * blade)))
with wave.open(str(Path(__file__).with_name("support_rotor.wav")), "wb") as wav:
    wav.setparams((1, 2, rate, len(out), "NONE", "not compressed"))
    wav.writeframes(out.tobytes())
