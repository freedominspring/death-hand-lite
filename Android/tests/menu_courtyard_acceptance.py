"""Compare captures from actual separate runs, not synthesized game frames."""
import argparse
import json
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image, ImageStat


def facade_luminance(path):
    # At the unmodified two-seat spawn, these two normalized regions lie on masonry,
    # below the sky/HUD and above the low wall. See the corresponding contact sheet.
    with Image.open(path) as source:
        image = source.convert("L")
        w, h = image.size
        boxes = [(int(w * (seat / 2 + .13)), int(h * .29),
                  int(w * (seat / 2 + .23)), int(h * .37)) for seat in range(2)]
        return [round(ImageStat.Stat(image.crop(box)).mean[0], 2) for box in boxes]


def check(windows, previous, current):
    ref = facade_luminance(windows / "colditz/frame-2.png")
    old = facade_luminance(previous / "peer-colditz-shoulder-2.png")
    new = facade_luminance(current / "peer-colditz-shoulder-2.png")
    hints = {node.get("content-desc") for node in ET.parse(current / "pad-footer.xml").iter("node")}
    expected = {"A: Select", "B: Back", "LT/RT: Sections", "RS: Details", "Y: Controls", "X: Status"}
    if not expected <= hints:
        raise ValueError("Absent or inaccessible prompts: " + str(expected - hints))
    for file, value in [("form-before-loss", "a"), ("form-without-pad", "a"), ("form-continued", "ab")]:
        if not any(n.get("class") == "android.widget.EditText" and n.get("text") == value
                   for n in ET.parse(current / (file + ".xml")).iter("node")):
            raise ValueError("Open profile text did not survive " + file)
    return {"reference":ref, "previous":old, "current":new,
            "closer_to_reference":[abs(n-r) < abs(o-r) for r,o,n in zip(ref,old,new)],
            "note":"8-bit mean luminance; separate live runs, not synchronized pixel references.",
            "accessible_footer_actions":sorted(expected), "hotplug_preserved_text":True}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ["windows", "previous", "current"]:
        parser.add_argument(arg, type=Path)
    a = parser.parse_args()
    print(json.dumps(check(a.windows, a.previous, a.current), indent=2))
