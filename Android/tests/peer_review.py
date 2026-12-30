"""Make a side-by-side QA sheet from actual gameplay captures; never render fake frames."""
import argparse
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps


def make_sheet(windows, android, out, world, version):
    width, height, margin, gutter = 600, 338, 18, 14
    canvas = Image.new("RGB", (2 * width + 2 * margin + gutter, 72 + 2 * (height + 38) + margin), "#131719")
    draw = ImageDraw.Draw(canvas)
    font = ImageFont.load_default(size=20)
    draw.text((margin, 10), f"Death Hand Lite | {world.title()} split-screen", font=font, fill="white")
    small = ImageFont.load_default(size=16)
    draw.text((margin, 40), "Separate live runs. Both human seats are shown; timestamps and lighting are not synchronized.",
              font=small, fill="#bdc8ca")
    for row, label in enumerate(("Spawn: both shoulder cameras", "After Player 1 moves")):
        paths = (windows / world / f"frame-{row + 2}.png",
                 android / f"peer-{world}-{'shoulder-2' if row == 0 else 'separated'}.png")
        for col, path in enumerate(paths):
            x, y = margin + col * (width + gutter), 72 + row * (height + 38)
            draw.text((x, y), f"{'Windows Lite 0.1.3' if col == 0 else 'Android ' + version} | {label}",
                      font=small, fill="#eece87")
            with Image.open(path) as source:
                frame = ImageOps.contain(source.convert("RGB"), (width, height), Image.Resampling.LANCZOS)
            canvas.paste(frame, (x + (width - frame.width) // 2, y + 27 + (height - frame.height) // 2))
    canvas.save(out / (world + "-comparison.png"))


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    for key in ("windows", "android", "output"):
        cli.add_argument(key, type=Path)
    cli.add_argument("--version", default="dev17")
    args = cli.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    for world in ("bunker", "colditz"):
        make_sheet(args.windows, args.android, args.output, world, args.version)
