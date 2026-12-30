"""Pair the real Windows sections and focused Android menus. Inputs must be test captures."""
import argparse
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps


def generate(win, guest, dest, version):
    dest.mkdir(exist_ok=True, parents=True)
    font=ImageFont.load_default(size=17)
    for page,items in enumerate((
            [(0,"Play","01-main"),(1,"Split Screen","menu-split"),(2,"Farm","menu-farm")],
            [(3,"Records","menu-records"),(4,"Profiles","menu-profiles"),(5,"Settings","menu-settings")])):
        sheet=Image.new("RGB",(1214,3*373+18),"#14191d")
        draw=ImageDraw.Draw(sheet)
        for row,(index,title,name) in enumerate(items):
            active = guest / "controller-play.png" if index == 0 else guest / f"{name}.png"
            if not active.is_file():
                active = guest / f"{name}.png"
            for col,path in enumerate((win / f"frame-{index}.png",active)):
                x,y=10+col*602,8+row*373
                draw.text((x,y),("Windows 0.1.3" if col==0 else "Android "+version)+" | "+title,
                          font=font,fill="#eace93")
                with Image.open(path) as source:
                    frame=ImageOps.contain(source.convert("RGB"),(590,337),Image.Resampling.LANCZOS)
                sheet.paste(frame,(x+(590-frame.width)//2,y+27+(337-frame.height)//2))
        sheet.save(dest / f"menu-sections-{page+1}.png")


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("windows","guest","output"):
        p.add_argument(key,type=Path)
    p.add_argument("--version",required=True)
    a=p.parse_args()
    generate(a.windows,a.guest,a.output,a.version)
