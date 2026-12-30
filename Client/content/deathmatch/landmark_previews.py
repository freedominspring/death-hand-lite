"""Generate the arena-menu landmark renders with a separately built Sculta CLI."""
import argparse
from pathlib import Path
import subprocess
import tempfile
from PIL import Image
from author_arenas import ASSETS

LANDMARKS = {
    "dry_dock": """
base = box(9,5,.36,z0=0) | mat("tidewall",color=(.24,.34,.37))
jetty = box(8,1.75,.36,at=(0,1.3,.35)) | mat("stone",color=(.42,.45,.46))
crane_pier = box(.85,.85,3.9,at=(-2.5,1.25,2.45)) | mat("ochre paint",color=(.84,.47,.11))
crane_beam = box(5.8,.56,.52,at=(-.4,1.25,4.65)) | mat("ochre paint",color=(.84,.47,.11))
hoist = box(.10,.10,2.2,at=(2,1.25,3.4)) | mat("steel",color=(.18,.19,.17))
crates = box(1.26,.91,.71,at=[(-1.2,-1.5,.73),(.24,-1.5,.73),(1.68,-1.5,.73)]) | mat("old freight",color=(.38,.24,.16))
""",
    "lantern_row": """
base = box(9,5,.28,z0=0) | mat("street",color=(.20,.22,.27))
posts = box(.26,.28,2.7,at=[(-3,-1.1,1.6),(-3,1.1,1.6),(0,-1.1,1.6),(0,1.1,1.6),(3,-1.1,1.6),(3,1.1,1.6)]) | mat("lacquer",color=(.37,.15,.13))
roof = box(7,2.95,.27,at=(0,0,3.0)) | mat("roof tiles",color=(.18,.26,.30))
red_lanterns = cyl(.24,.50,segs=12,at=[(-2.2,-1.4,2.4),(-.72,-1.4,2.4),(.72,-1.4,2.4),(2.2,-1.4,2.4)]) | mat("paper",color=(.92,.28,.13))
planter = box(1.65,.63,.48,at=(1,1.9,.52)) | mat("moss",color=(.28,.43,.31))
""",
    "alpine_switch": """
base = box(9,5,.28,z0=0) | mat("granite snow",color=(.73,.83,.86))
ties = box(.23,2.2,.11,at=[(x*.75-3.75,-.55,.35) for x in range(11)]) | mat("ties",color=(.30,.28,.25))
rails = box(8.5,.12,.14,at=[(0,-1.3,.44),(0,.2,.44)]) | mat("track",color=(.32,.33,.35))
carriage = box(6.6,1.53,1.44,at=(.03,-.55,1.27)) | mat("red enamel",color=(.74,.17,.15))
glass = box(.64,.06,.42,at=[(x*.87-2.6,-1.34,1.52) for x in range(7)]) | mat("window",color=(.19,.28,.33))
roof = box(6.73,1.64,.31,at=(.03,-.55,2.08)) | mat("roof",color=(.40,.44,.47))
""",
    "ochre_court": """
base = box(9,5,.30,z0=0) | mat("sunbaked ground",color=(.64,.42,.23))
arch = box(6.6,.78,3.22,at=(0,.9,1.91)) | cut(box(1.25,1.2,1.46,at=(0,.9,.95)),at=[(-2.1,0,0),(0,0,0),(2.1,0,0)]) | cut(cyl(.625,1.2,axis=y,segs=24,at=(0,.9,1.68)),at=[(-2.1,0,0),(0,0,0),(2.1,0,0)]) | mat("ochre adobe",color=(.83,.56,.32))
ledge = box(7.1,.96,.17,at=(0,.9,3.56)) | mat("top course",color=(.63,.34,.20))
cistern = cyl(.85,.38,segs=12,at=(2,-1.22,.5)) | mat("cistern",color=(.50,.38,.28))
""",
    "midway": """
boardwalk = box(9,5,.30,z0=0) | mat("old timber",color=(.50,.35,.24))
booth = box(3.6,1.85,1.62,at=(0,.8,1.16)) | mat("teal enamel",color=(.14,.56,.54))
counter = box(3.57,.55,.2,at=(0,-.28,1.21)) | mat("cream",color=(.92,.79,.57))
canopy_red = box(.34,2.8,.18,at=[(x*.72-1.44,.25,2.3) for x in range(5)]) | mat("red fabric",color=(.79,.27,.21))
canopy_cream = box(.38,2.8,.18,at=[(x*.72-1.80,.25,2.3) for x in range(6)]) | mat("cream fabric",color=(.94,.82,.62))
sign = box(2.9,.19,.48,at=(0,1.12,2.52)) | mat("letter board",color=(.21,.36,.36))
""",
    "painted_steps": """
base = box(9,5,.31,z0=0) | mat("street",color=(.28,.34,.38))
steps = union([box(3.4,.63,.29+x*.24,at=(0,x*.59-1.46,.40+x*.12)) for x in range(6)]) | mat("stair",color=(.65,.61,.51))
salmon = box(1.85,3.4,2.08,at=(-2.79,.40,1.36)) | mat("salmon facade",color=(.79,.35,.29))
blue = box(2.0,2.85,2.7,at=(2.89,.95,1.68)) | mat("ocean facade",color=(.18,.48,.64))
roof_left = box(2.02,3.6,.24,at=(-2.79,.40,2.50)) | mat("dark roof",color=(.25,.26,.28))
roof_right = box(2.21,3.04,.24,at=(2.89,.95,3.12)) | mat("dark roof",color=(.25,.26,.28))
""",
    "brass_arcade": """
base = box(9,5,.28,z0=0) | mat("paving mosaic",color=(.39,.40,.36))
left_vault = box(1.8,3.1,2.47,at=(-2.8,.05,1.52)) | mat("limestone",color=(.72,.63,.47))
right_vault = box(1.8,3.1,2.47,at=(2.8,.05,1.52)) | mat("limestone",color=(.72,.63,.47))
shutters = box(1.54,.13,1.38,at=[(-2.8,-1.55,1.38),(2.8,-1.55,1.38)]) | mat("blue paint",color=(.19,.41,.54))
arch = box(3.8,.84,3.2,at=(0,.87,1.88)) | cut(box(2.53,1.33,1.42,at=(0,.87,.98))) | cut(cyl(1.265,1.33,axis=y,segs=24,at=(0,.87,1.68))) | mat("warm plaster",color=(.79,.59,.36))
brass = cyl(.27,.51,segs=12,at=[(-.72,.30,2.08),(.72,.30,2.08)]) | mat("hammered brass",color=(.82,.55,.21),metallic=.61)
""",
}


def render(cli):
    for key, code in LANDMARKS.items():
        with tempfile.TemporaryDirectory(prefix="lite-sculpta-") as scratch:
            source, preview = Path(scratch)/"source.sculta", Path(scratch)/"render.png"
            source.write_text(code.strip()+"\n",encoding="ascii")
            subprocess.run([cli,"eval","--strict","--scene","--view","iso","--render",str(preview),str(source)],check=True)
            with Image.open(preview) as model:
                model = model.convert("RGB")
                model.thumbnail((640,400),Image.Resampling.LANCZOS)
                model.save(ASSETS/f"{key}-landmark.jpg",quality=90,optimize=True)


if __name__ == "__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("sculta",help="Path to the standalone Sculta CLI")
    render(p.parse_args().sculta)
