"""Prepare runtime surfaces and Beacon frames from the original ImageGen outputs."""
import argparse
import json
from pathlib import Path
from PIL import Image, ImageDraw
from author_arenas import atlas, ASSETS

CLIENT = Path(__file__).resolve().parents[2]
BEACON = CLIENT / "assets" / "beacon70"


def prepare():
    atlas()
    with Image.open(BEACON / "source-six-poses.png") as source:
        assert source.size == (1536, 1024) and source.mode == "RGBA"
        frames = []
        for index in range(6):
            x, y = 512*(index%3), 512*(index//3)
            pose = source.crop((x,y,x+512,y+512))
            lo, hi = pose.getchannel("A").getextrema()
            assert lo == 0 and hi >= 250
            pose.save(BEACON / f"pose-{index}.png", optimize=True)
            frames.append(pose)

    # The wall panel uses the same original artwork as the viewmodel.
    art = frames[0].crop((85, 151, 475, 354))
    art.thumbnail((424, 173), Image.Resampling.LANCZOS)
    panel = Image.new("RGBA", (480, 200), (0, 0, 0, 0))
    draw = ImageDraw.Draw(panel)
    draw.rounded_rectangle((5, 9, 475, 191), 19, fill=(16,24,24,246), outline=(89,158,146,255), width=4)
    panel.alpha_composite(art, ((480-art.width)//2, (200-art.height)//2))
    panel.save(BEACON / "wall-buy.png", optimize=True)

    bunker=json.loads((CLIENT/"content"/"dead_signal_content.json").read_text(encoding="utf-8-sig"))
    for key, dest_name, art_poses in (
        ("weaponSheet", "weapon-sheet.png", [0,1,0,4,5,0]),
        ("weaponAdsSheet", "weapon-ads-sheet.png", [2]),
        ("wallBuySheet", "wall-buy-sheet.png", [-1]),
    ):
        bitmap = Image.open(CLIENT / bunker["assets"][key]).convert("RGBA")
        w,h = bitmap.size
        assert w%5 == 0 and h%len(art_poses) == 0
        cw,ch = w//5, h//len(art_poses)
        w = cw*5
        extended = Image.new("RGBA", (w+cw,h))
        extended.paste(bitmap.crop((0,0,w,h)))
        for row, frame in enumerate(art_poses):
            tile = (panel if frame == -1 else frames[frame]).copy()
            tile.thumbnail((cw,ch), Image.Resampling.LANCZOS)
            extended.paste(tile, (w+(cw-tile.width)//2, row*ch+(ch-tile.height)//2))
        extended.save(BEACON / dest_name, optimize=True)
        assert extended.crop((0,0,w,h)).tobytes() == bitmap.tobytes(),f"Changed legacy {key} pixels"


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--originals", type=Path, nargs=3, metavar=("BOARD1","BOARD2","BEACON"))
    p.add_argument("--details",type=Path,nargs=2,metavar=("DETAIL1","DETAIL2"))
    args = p.parse_args()
    if args.originals:
        ASSETS.mkdir(parents=True, exist_ok=True)
        BEACON.mkdir(parents=True, exist_ok=True)
        for i, path in enumerate(args.originals[:2]):
            Image.open(path).convert("RGB").save(ASSETS / f"material-board-{i+1}.jpg", quality=95, subsampling=0, optimize=True)
        with Image.open(args.originals[2]) as beacon:
            beacon.convert("RGBA").save(BEACON / "source-six-poses.png", optimize=True)
    if args.details:
        for i,path in enumerate(args.details,1):
            with Image.open(path) as board:
                board.convert("RGB").save(ASSETS/f"detail-board-{i}.jpg",quality=95,subsampling=0,optimize=True)
    prepare()
