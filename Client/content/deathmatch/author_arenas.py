"""Bake deterministic arena footprints and atlas crops from the authored Lite layouts."""
from pathlib import Path
import argparse
from PIL import Image

HERE = Path(__file__).resolve().parent
ASSETS = HERE.parent.parent / "assets" / "deathmatch"

# Read left to right across each itinerary. Links are deliberately offset.
# World coordinates are engine cells, not a measured copy of the source place.
ARENAS = [
 ("dry_dock",52,39,"#7199b4","#ccd9dc",2,[
   ("Bait Shed",6,10,1),("Boathouse",18,8,1),("Crane Walk",34,8,0),("Paint Shop",46,10,1),
   ("Slipway",6,27,0),("Winch Yard",24,20,0),("Pallet Stack",37,20,0),("Tool Yard",46,28,1),
   ("Freight Lane",20,31,0),("Dry Berth",36,31,0)],
   ["0123765410","458973","158","269","67"],[(27,12,4,2),(30,24,3,2),(12,21,2,3),(40,14,2,2)]),
 ("lantern_row",42,34,"#60758e","#dbc3a6",2,[
   ("Tea Kiosk",6,9,1),("West Arcade",15,7,1),("East Arcade",27,7,1),("Corner Store",35,9,1),
   ("Tile Alley",6,22,0),("Lantern Court",20,16,0),("Service Alley",35,22,0),
   ("Loading Door",13,27,1),("Mid Cut",20,24,1),("Bike Bay",28,27,1)],
   ["01540","52365","4796","789","58"],[(10,15,2,3),(30,16,2,3),(16,21,2,2),(24,21,2,2)]),
 ("alpine_switch",60,44,"#82aac6","#e1e7ec",2,[
   ("Plow Yard",7,12,0),("Snow Shed",21,8,1),("Switch Hut",37,8,1),("Depot",53,12,1),
   ("Signal Steps",7,32,0),("West Crossing",15,22,0),("Red Carriage",29,18,0),("East Crossing",44,22,0),
   ("Platform",23,34,0),("Ramp",39,34,0),("Tool Room",53,32,1)],
   ["01237650","0489A3","58","79","15","27"],[(25,21,11,2),(29,28,4,2),(49,24,2,3),(13,27,3,2)]),
 ("ochre_court",49,39,"#7babc7","#f2c38f",2,[
   ("Clay Gate",6,10,0),("Blue Awning",18,8,1),("Kiln Walk",31,8,1),("Pottery Yard",42,10,0),
   ("Palm Yard",6,28,0),("West Arch",14,20,1),("Dry Basin",24,19,0),("East Arch",34,20,1),
   ("Baffle Lane",17,31,0),("Red Steps",31,31,0),("Tanners Yard",42,28,0)],
   ["01237650","0489A3","58","79","15","27"],[(22,21,5,2),(22,13,4,2),(10,23,2,2),(37,26,3,2)]),
 ("midway",55,39,"#6ba7cb","#efcfac",2,[
   ("Ticket Gate",6,11,0),("Boardwalk",19,8,0),("Wheel Plaza",36,8,0),("Ocean Gate",48,11,0),
   ("Prize Store",6,28,1),("Teal Pavilion",13,20,1),("Center Booths",27,18,0),("Game Booths",42,19,1),
   ("Service Cut",18,31,0),("Concession",34,31,1),("Backlot",48,28,0)],
   ["01237650","0489A3","58","69","27","7A"],[(22,12,3,2),(35,22,3,2),(23,23,2,2),(48,21,2,3)]),
 ("painted_steps",53,41,"#6a9eb1","#e3b399",2,[
   ("Upper Landing",6,11,0),("Painted Square",22,8,0),("Blue House",37,8,1),("Upper Gate",46,11,0),
   ("Lower Gate",6,30,0),("Steps Lane",13,21,0),("Mural Turn",26,19,0),("Ramp",40,21,0),
   ("Lower Market",18,33,0),("Green Lane",32,33,0),("Workshop",46,30,1)],
   ["01237650","0489A3","58","69","16","7A"],[(17,14,3,2),(31,13,4,2),(24,27,3,2),(43,16,2,2)]),
 ("brass_arcade",45,37,"#8baac0","#dfc7aa",2,[
   ("Copper Entry",6,9,1),("North Vault",16,7,1),("Blue Shutters",28,7,1),("Spice Gate",39,9,1),
   ("Workshop",6,27,1),("Brass Court",12,18,0),("Central Pier",22,19,1),("Light Court",33,18,0),
   ("Delivery Cut",16,29,1),("Tile Walk",29,29,1),("East Passage",39,27,1)],
   ["01237650","5489A7","15","27","68","69"],[(15,12,2,2),(30,12,2,2),(21,22,4,2),(34,24,2,2)]),
]

# Landmark groups reference node IDs above. Floor markers use world coordinates;
# they do not follow the camera, change collision or clutter the spawn pockets.
LANDMARK_SURFACES = {
 "dry_dock": ([2, 5, 9], [1, 3], 0, [(6,23,2,8),(34,4,2,10),(28,29,12,2)]),
 "lantern_row": ([0, 1, 2, 3], [5, 9], 3, [(4,18,8,2),(13,22,16,1),(18,14,5,5)]),
 "alpine_switch": ([1, 2, 8], [3, 10], 0, [(11,21,38,3),(24,32,14,2)]),
 "ochre_court": ([0, 5, 7], [1, 2, 10], 3, [(19,15,11,8),(9,21,8,2),(31,21,8,2)]),
 "midway": ([4, 7, 9], [0, 5, 6], 0, [(4,9,44,2),(12,18,10,2),(28,29,15,2)]),
 "painted_steps": ([0, 3, 6], [2, 5, 7, 9], 0, [(9,17,12,2),(18,30,15,2),(32,20,12,3)]),
 "brass_arcade": ([2, 4, 7], [1, 3, 6, 10], 3, [(11,16,4,4),(31,16,4,4),(14,28,16,2)]),
}

# Each branch cuts across an unused island between two existing lanes. Bends
# and local roofs give the route an identity without exposing the next spawn.
PASSAGES = {
 "dry_dock": ("Pump Gallery", [(18,8),(18,14),(23,14),(23,20)], (18,12,6,4), True),
 "lantern_row": ("Kitchen Passage", [(15,7),(15,12),(11,12),(11,18),(6,18)], (10,11,6,4), True),
 "alpine_switch": ("Snow Fence Traverse", [(29,18),(26,18),(26,25),(21,25),(21,33)], (21,23,6,4), False),
 "ochre_court": ("Kiln Passage", [(31,8),(31,12),(27,12),(27,17),(24,17)], (26,11,6,4), True),
 "midway": ("Booth Service Walk", [(19,8),(19,14),(23,14),(23,18),(27,18)], (18,12,6,4), True),
 "painted_steps": ("Mural Switchback", [(26,19),(26,23),(31,23),(31,28),(35,28),(35,32)], (25,21,7,4), False),
 "brass_arcade": ("Coppersmith Hall", [(22,19),(22,14),(25,14),(25,10),(28,10)], (21,12,5,5), True),
}

# Search sites, an extra traversable cut, and the solid screens that define it.
# Keep every playable surface on the collision plane. The court and its roof
# are exported once for both platforms, not painted as non-solid scenery.
CIRCUITS = {
 "dry_dock": ("Chain Locker", (25,8),(29,19), [(13,15),(13,11),(15,11)], (12,11,5,6), True,
     [(15,5,2,4),(32,8,2,4),(20,7,1,3),(38,18,2,4),(23,21,3,2),(12,29,2,4),(27,29,2,3),(8,20,3,1)]),
 "lantern_row": ("Tea Garden", (18,9),(20,24), [(20,16),(26,16),(26,12),(28,12)], (24,11,5,7), False,
     [(16,7,1,4),(24,5,2,4),(19,17,3,1),(27,18,3,2),(6,12,2,3),(33,14,3,1),(14,24,1,4),(28,26,2,3)]),
 "alpine_switch": ("Signal Cabin", (30,8),(31,33), [(36,19),(36,26),(41,26),(41,31)], (35,23,7,5), True,
     [(14,6,2,4),(25,8,2,4),(38,6,1,4),(46,9,2,3),(30,16,2,3),(9,32,2,3),(22,31,1,4),(37,33,2,4),(46,31,2,3)]),
 "ochre_court": ("Glaze Yard", (24,8),(26,30), [(16,19),(16,24),(21,24),(21,29)], (15,22,8,5), False,
     [(14,5,2,4),(24,9,3,1),(30,6,2,4),(21,17,2,3),(34,18,2,3),(6,22,2,2),(12,30,2,4),(23,28,1,3),(32,31,2,3)]),
 "midway": ("Projection Booth", (27,8),(30,31), [(38,9),(38,13),(34,13),(34,18)], (33,11,7,5), True,
     [(15,6,2,4),(24,8,1,3),(35,6,2,4),(22,17,2,4),(37,17,2,3),(8,16,3,2),(14,31,1,3),(23,29,2,3),(37,31,2,3),(43,28,2,3)]),
 "painted_steps": ("Hilltop Studio", (26,9),(29,32), [(37,9),(37,15),(34,15),(34,20)], (33,12,6,5), True,
     [(14,8,2,4),(22,5,2,4),(33,7,1,4),(21,19,2,3),(38,19,2,4),(14,29,2,3),(23,32,2,4),(34,30,1,4),(42,27,2,4)]),
 "brass_arcade": ("Fountain Walk", (21,7),(23,28), [(15,9),(15,14),(18,14),(18,18)], (14,11,6,5), False,
     [(14,5,1,4),(25,7,2,4),(30,5,1,3),(20,16,2,3),(29,17,2,3),(7,26,2,2),(15,28,2,4),(25,26,2,3),(31,29,1,4)]),
}

def bake(arena):
    key,w,h,sky1,sky2,r,nodes,routes,blocks = arena
    out=[f"DHL-ARENA-1|{w}|{h}",f"light|{sky1}|{sky2}"]
    material={}
    def area(x,y,width,height):
        return {(a,b) for a in range(max(1,x),min(w-1,x+width))
                      for b in range(max(1,y),min(h-1,y+height))}
    floor=set()
    route_center=set()
    for route in routes:
        ids=[int(ch,16) for ch in route]
        for i,j in zip(ids,ids[1:]):
            _,x,y,_=nodes[i]
            _,xx,yy,_=nodes[j]
            for t in range(max(abs(xx-x),abs(yy-y))*2+1):
                ratio=t/max(1,max(abs(xx-x),abs(yy-y))*2)
                a,b=round(x+(xx-x)*ratio),round(y+(yy-y)*ratio)
                route_center.add((a,b))
                floor |= area(a-r,b-r,r*2+1,r*2+1)
    passage,points,(zx,zy,zw,zh),covered=PASSAGES[key]
    path=set()
    for (x,y),(xx,yy) in zip(points,points[1:]):
        assert x==xx or y==yy
        for a in range(min(x,xx),max(x,xx)+1):
            for b in range(min(y,yy),max(y,yy)+1):path.add((a,b))
    # Preserve a real three-wide channel at every turn; decoration cannot pinch it shut.
    walk={p for x,y in path for p in area(x-1,y-1,3,3)}
    floor |= walk
    out.append(f"zone|side_passage|{passage}|{zx}|{zy}|{zw}|{zh}|33|{35 if covered else 34}|{'in' if covered else 'out'}")
    for i,(name,x,y,inside) in enumerate(nodes):
        floor |= area(x-4,y-3,9,7)
        out.append(f"zone|arena_{i}|{name}|{x-4}|{y-3}|9|7|{32+i%2}|{35 if inside else 34}|{'in' if inside else 'out'}")
    out.append(f"zone|arena_circuit|{key.replace('_',' ').title()}|0|0|{w}|{h}|32|34|out")
    # Spawn volleys use a grid within four protected corners, with two exits each.
    spawn=[]
    for k,(i,j) in enumerate(((0,1),(3,2),(4,8),(len(nodes)-1,9))):
        _,nx,ny,_=nodes[i]; _,tx,ty,_=nodes[j]
        sx=nx; sy=ny+(-4 if k<2 else 5)
        sign=1 if tx>nx else -1
        pocket=area(sx-4,sy-2,9,5)
        floor |= pocket
        for y in range(min(sy,ny),max(sy,ny)+1):
            floor |= area(sx-2,y,5,1)
        for a in range(0,9):
            ratio=a/8
            p=round(sx+sign*2+(tx-sx-sign*2)*ratio)
            q=round(sy+(ty-sy)*ratio)
            floor |= area(p-1,q-1,3,3)
        spawn.extend([(sx+0.5,sy+0.5),(sx+sign*3+0.5,sy+0.5),(sx-sign*3+0.5,sy+0.5)])
    hero, secondary, landmark, marking = LANDMARK_SURFACES[key]
    for i,(x,y,bw,bh) in enumerate(blocks):
        # Covers never occupy the exact centerline. A taller signature object is
        # purely an opaque part of the existing map collision system.
        shape=area(x,y,bw,bh)-route_center-walk
        for p in shape:
            floor.discard(p)
            material[p]=(37+landmark if i==0 else (40 if i==2 else 36), 1.65 if i==0 else 1.12)
    name,a,b,bends,(cx,cy,cw,ch),roof,screens=CIRCUITS[key]
    out.insert(2,f"zone|cross_lane|{name}|{cx}|{cy}|{cw}|{ch}|32|{35 if roof else 34}|{'in' if roof else 'out'}")
    branch=set()
    for (x,y),(tx,ty) in zip(bends,bends[1:]):
        assert x==tx or y==ty
        branch |= area(min(x,tx)-1,min(y,ty)-1,abs(x-tx)+3,abs(y-ty)+3)
    floor |= branch
    pads = set()
    for x,y in (a,b):
        assert all((x+.5-px)**2+(y+.5-py)**2>=64 for px,py in spawn), (key,x,y)
        pads |= area(x-1,y-1,3,3)
        out.append(f"#site|{x+.5}|{y+.5}")
    floor |= pads
    safe = walk | branch | pads
    if key=="ochre_court":
        # Leave a passing bay on both sides of the pottery kiln corner.
        bay = area(11,9,6,3)
        floor |= bay
        safe |= bay
    for x,y in spawn:
        safe |= area(int(x)-1,int(y)-1,3,3)
    # Install designed landmarks first. Avoid one-cell dead ends and never
    # trade a reachable route for a decorative divider.
    for i,(x,y,bw,bh) in enumerate(screens):
        shape = (area(x,y,bw,bh) & floor) - safe
        if len(shape)<2 or not connected(floor-shape): continue
        floor -= shape
        for p in shape: material[p]=(37+landmark if i%2 else 36, 1.32 if i%2 else 1.68)
    add_cover(floor, spawn, material, w, h, landmark, safe)
    path |= branch | pads
    # Wall materials and facade heights are deterministic, readable at room scale.
    for y in range(h):
        run=None
        def close(x):
            if run is not None:
                flags,start=run
                if flags[0]=="floor":
                    out.append(f"floor|{start}|{y}|{x-start}|1")
                else:
                    out.append(f"block|{start}|{y}|{x-start}|1|{flags[1]}|{flags[2]}")
        for x in range(w):
            if (x,y) in floor: flags=("floor",)
            elif 0<x<w-1 and 0<y<h-1 and (x,y) in material:
                flags=("block",*material[x,y])
            elif 0<x<w-1 and 0<y<h-1 and any((x+dx,y+dy) in floor for dx,dy in [(-1,0),(1,0),(0,-1),(0,1)]):
                n=min(range(len(nodes)),key=lambda i:(nodes[i][1]-x)**2+(nodes[i][2]-y)**2)
                _,nx,ny,_=nodes[n]
                section=max(abs(x-nx),abs(y-ny))
                detail = (x if abs(x-nx)<abs(y-ny) else y) % 8
                art = 32+n%2
                if section <= 5 and n in hero and detail in (1,2,3,4):
                    art=37
                elif section <= 6 and n in secondary and detail in (4,5,6):
                    art=40
                elif section <= 5 and detail in (0,6):
                    art=38
                flags=("block",art,[1.4,1.6,1.9,1.5][n%4])
            else: flags=None
            if flags != (run[0] if run else None):
                close(x)
                run=(flags,x) if flags else None
        close(w)
    for x,y,mw,mh in marking:
        for oy in range(y,y+mh):
            for ox in range(x,x+mw):
                if (ox,oy) in floor: out.append(f"surface|{ox}|{oy}|39")
    for x,y in sorted(path):
        out.append(f"surface|{x}|{y}|39")
    for x,y in spawn:
        out.append(f"spawn|{x}|{y}")
    start=(int(spawn[0][0]),int(spawn[0][1]))
    seen={start}; queue=[start]
    for x,y in queue:
        for dx,dy in [(1,0),(-1,0),(0,1),(0,-1)]:
            p=(x+dx,y+dy)
            if p in floor and p not in seen:
                queue.append(p)
                seen.add(p)
    assert len(seen)==len(floor) and all((int(x),int(y)) in seen for x,y in spawn),key
    return "\n".join(out)+"\n"


def connected(floor):
    start=min(floor)
    seen={start}
    queue=[start]
    for x,y in queue:
        for p in ((x+1,y),(x-1,y),(x,y+1),(x,y-1)):
            if p in floor and p not in seen: seen.add(p);queue.append(p)
    return seen==floor

def add_cover(floor, spawn, material, width, height, theme, reserved):
    """Break the most exposed lanes, favoring entry screens and keeping two ways out."""
    spawn_cells = {(int(x), int(y)) for x, y in spawn}
    directions = [(1,0),(1,1),(0,1),(-1,1),(-1,0),(-1,-1),(0,-1),(1,-1),
                  (2,1),(1,2),(-1,2),(-2,1),(-2,-1),(-1,-2),(1,-2),(2,-1)]
    protected = {(x+dx,y+dy) for x,y in spawn_cells
                 for dx,dy in ((0,0),(1,0),(-1,0),(0,1),(0,-1))}
    protected |= reserved
    assert connected(floor)

    # Count only lengthy, straight traces. Weight the first few steps from each
    # spawn so screens protect arrivals rather than simply decorating mid-map.
    for n in range(14):
        heat = {}
        for x,y in sorted(floor):
            is_spawn = (x,y) in spawn_cells
            if not is_spawn and (x+y)%3:
                continue
            for dx,dy in directions:
                scale = max(abs(dx),abs(dy))
                sight = []
                for t in range(1,22):
                    p = (x+round(t*dx/scale),y+round(t*dy/scale))
                    if p not in floor:
                        break
                    sight.append(p)
                if len(sight) < (6 if is_spawn else 9):
                    continue
                for k,p in enumerate(sight[1:-2],2):
                    if p not in protected:
                        heat[p] = heat.get(p,0) + (max(3,24-k*2) if is_spawn else 2)
        candidates = []
        for x,y in sorted(heat):
            for dx,dy in ((0,1),(1,0)):
                shape = {(x-dx,y-dy),(x,y),(x+dx,y+dy)}
                if shape <= floor and not shape & protected:
                    score = sum(heat.get(p,0) for p in shape)
                    candidates.append((-score,x,y,dx,dy,shape))
        for neg,x,y,dx,dy,shape in sorted(candidates):
            if -neg < 22:
                break
            trial = floor-shape
            if not connected(trial):
                continue
            floor.difference_update(shape)
            for p in shape:
                material[p] = (37+theme if n%3==0 else 36+n%2, 1.36 if n%3 else 1.58)
            break
        else:
            break


def atlas():
    sheets=[Image.open(ASSETS/f"material-board-{i}.jpg").convert("RGB") for i in (1,2)]
    details=[Image.open(ASSETS/f"detail-board-{i}.jpg").convert("RGB") for i in (1,2)]
    def tile(s, index):
        w,h=s.size
        x,y=(index%4)*w//4,(index//4)*h//4
        xx,yy=(index%4+1)*w//4,(index//4+1)*h//4
        return s.crop((x+5,y+5,xx-5,yy-5)).resize((192,192),Image.Resampling.LANCZOS)
    for i,m in enumerate(ARENAS):
        row=i if i<4 else i-4
        source=sheets[int(i>=4)]
        mats=[tile(source,4*row+n) for n in range(4)]
        landmark=[tile(details[int(i>=4)],4*row+n) for n in range(4)]
        extra=tile(sheets[1],12 if i==2 else (15 if i==0 else 13))
        out=Image.new("RGB",(768,2304))
        for n in range(48):
            # Slots 32-36 do not trigger the old renderer's random variation.
            art=landmark[n-37] if 37<=n<=40 else (extra if n==36 else mats[(n-32)%4])
            out.paste(art,((n%4)*192,(n//4)*192))
        out.save(ASSETS/f"{m[0]}.jpg",quality=88,optimize=True)


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--atlas",action="store_true")
    p.add_argument("--check",action="store_true")
    args=p.parse_args()
    for arena in ARENAS:
        dest=HERE/f"{arena[0]}.arena"
        data=bake(arena)
        if args.check:
            assert dest.read_text(encoding="utf8")==data, dest
        else:
            dest.write_text(data,encoding="utf8",newline="\n")
    if args.atlas:
        atlas()
