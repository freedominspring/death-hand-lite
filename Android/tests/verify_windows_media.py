"""Compare every signed APK sound and all eight enemy facings against the Windows source."""
import argparse
import hashlib
import io
import json
from pathlib import Path
from zipfile import ZipFile

from PIL import Image, ImageChops


def verify(client, apk):
    actors = json.loads((client / "content/directional_actor_sprites.json").read_bytes())
    actors = {actor["key"]: actor["files"] for actor in actors["actors"]}
    root = client / "assets/sounds"
    sounds = {f.relative_to(root).as_posix(): f for f in root.rglob("*")
              if f.suffix.lower() in {".mp3", ".wav", ".ogg"}}
    summary = {"audio_files": len(sounds), "actors": {}, "facings": 0, "largest_rgb_rounding": 0}
    with ZipFile(apk) as installed:
        assert set(sounds) == {f.removeprefix("assets/sound/") for f in installed.namelist()
                               if f.startswith("assets/sound/") and not f.endswith("/")}
        for name, file in sounds.items():
            assert hashlib.sha256(file.read_bytes()).digest() == hashlib.sha256(installed.read("assets/sound/" + name)).digest(), name
        for world, suffix in [("bunker", ""), ("colditz", "_colditz")]:
            data = json.loads((client / ("content/dead_signal_content" + suffix + ".json")).read_bytes())
            roster = [e["key"] for e in data["zombieCategories"]]
            rules = installed.read(f"assets/{world}/rules.tsv").decode("utf-8-sig").splitlines()
            assert [row.split("\t")[1] for row in rules if row.startswith("enemy\t")] == roster
            for i, name in enumerate(roster):
                keys = actors[world + "_" + name]
                sheet = Image.open(io.BytesIO(installed.read(f"assets/{world}/dir-{i}.png"))).convert("RGBA")
                assert len(keys) == 8 and sheet.size == (2048, 320)
                for j, file in enumerate(keys):
                    src = Image.open(client / file).convert("RGBA")
                    dst = sheet.crop((j * 256, 0, (j + 1) * 256, 320))
                    assert src.size == dst.size and src.getchannel("A").getbbox(), file
                    *rgb, alpha = ImageChops.difference(src, dst).getextrema()
                    rounding = max(high for _, high in rgb)
                    assert alpha == (0, 0) and rounding <= 1, (file, alpha, rgb)
                    summary["largest_rgb_rounding"] = max(rounding, summary["largest_rgb_rounding"])
                    summary["facings"] += 1
            summary["actors"][world] = roster
    return summary


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("client", type=Path)
    parser.add_argument("apk", type=Path)
    args = parser.parse_args()
    print(json.dumps(verify(args.client, args.apk), indent=2))
