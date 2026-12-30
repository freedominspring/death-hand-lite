"""Read a completed disposable Test-Emulator run. No device access or player data writes."""
import argparse
import functools
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path


def verify(root):
    passed = []

    @functools.lru_cache(maxsize=None)
    def nodes(page):
        return list(ET.parse(root / (page + ".xml")).iter("node"))

    def require(label, result):
        if not result:
            raise ValueError(label)
        passed.append(label)

    def row(page, prefix, contains="", focused=False):
        return any(n.get("text", "").startswith(prefix) and contains in n.get("text", "")
                   and (not focused or n.get("focused") == "true") for n in nodes(page))

    require("Keyboard: focused second, first, last and open", all((
        row("keyboard-wasd", "Split Screen", focused=True),
        row("keyboard-first", "Horde Survival", focused=True),
        row("keyboard-last", "Exit Game", focused=True), row("keyboard-open-match", "Start solo"))))
    require("Per-operator keyboard edit and restoration", row("keyboard-changed", "Move forward", "X")
            and row("keyboard-restored", "Move forward", "W"))
    require("Controller binding edit and restoration", row("pad-jump-bound", "Jump / skip replay", "B")
            and row("pad-jump-restored", "Jump / skip replay", "A"))
    require("Disposable PIN set and removed", row("pad-pin-set", "Remove access PIN")
            and row("pad-pin-removed", "Set optional PIN"))
    for page, expected in (("form-before-loss", "a"), ("form-without-pad", "a"), ("form-continued", "ab")):
        require("Profile form: " + page, any(n.get("class") == "android.widget.EditText" and n.get("text") == expected for n in nodes(page)))
    def miner(page, detail):
        for n in nodes(page):
            text = n.get("text", "")
            m = re.match(r"Hand-Crank Miner #(\w+)", text)
            if m and detail in text:
                return m[1]
    listed = miner("pad-listed", "Listed: 1 GOLD")
    require("Same miner listed, cancel preserved listing, confirm withdrew",
            bool(listed) and listed == miner("pad-withdraw-cancelled", "Listed: 1 GOLD") == miner("pad-withdraw-complete", "power"))
    require("Farm fee share and detailed standings", row("farm-fee-share", "Your estimated next fee share:")
            and any(all(t in n.get("text", "") for t in ("LV ", "Best ", "Kills ", "Runs ")) for n in nodes("records-ranked-detail")))
    def setting(page, prefix):
        return next(n.get("text") for n in nodes(page) if n.get("class") == "android.widget.Button" and n.get("text", "").startswith(prefix))
    start = setting("pad-bot-before", "Bot Skill")
    require("Controller bot skill changed and restored", start != setting("pad-bot-changed", "Bot Skill")
            and start == setting("pad-bot-restored", "Bot Skill"))
    require("Controller class discard and save", row("pad-class-draft", "Perk 1", "Quick Hands")
            and row("pad-class-discarded", "Perk 1", "None") and row("pad-class-saved", "Perk 1", "Quick Hands"))
    require("Default class restored", row("pad-class-default", "Edit Class 5")
            and not row("pad-class-default", "Active Class"))
    log = (root / "app.log").read_text(encoding="utf-8-sig")
    observed = set(re.findall(r"Map ready: (\w+) mode=(\d) seats=(\d)", log))
    required = {(name, str(mode), str(seats)) for name in ("bunker", "colditz") for seats in (1, 2)
                for mode in ((0, 2) if seats == 1 else (0, 1, 2))}
    require("Four solo and six split configurations", required <= observed)
    require("Reconnected original split seats", "Seats restored: P1=Lite test controller 1; P2=Lite test controller 2" in log)
    result = (root / "result-menu-check.txt").read_text(encoding="utf-8-sig")
    require("Controller results, standings and return", "career=PASS awards" in result and "INSTRUMENTATION_CODE: -1" in result)
    return {"passed": passed, "guest_configurations": len(required),
            "boundary": "Android emulator and virtual controllers. Not real Bluetooth or phone certification."}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("guest", type=Path)
    print(json.dumps(verify(parser.parse_args().guest), indent=2))
