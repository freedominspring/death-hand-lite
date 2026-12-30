using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DeadSignalNative
{
    internal sealed class LiteArena
    {
        internal readonly string Id, Name, Place, Detail;
        internal LiteArena(string id, string name, string place, string detail)
        { Id = id; Name = name; Place = place; Detail = detail; }
    }

    internal static class LiteArenaPack
    {
        // Append only: Android careers store map indices, and earlier records are immutable.
        internal static readonly LiteArena[] Added = {
            new LiteArena("dry_dock","Dry Dock","Reykjavik","Winch yard, boathouse and salt-worn freight lanes."),
            new LiteArena("lantern_row","Lantern Row","Osaka","Two covered arcade loops around Lantern Court."),
            new LiteArena("alpine_switch","Alpine Switch","Bernina","Red carriage, stone snow shed and offset crossings."),
            new LiteArena("ochre_court","Ochre Court","Ounila Valley","Shaded adobe arches framing a dry basin."),
            new LiteArena("midway","Midway","Brooklyn","Striped stalls, teal pavilion and an offset boardwalk."),
            new LiteArena("painted_steps","Painted Steps","Valparaiso","Painted switchbacks with scenic terraces."),
            new LiteArena("brass_arcade","Brass Arcade","Istanbul","Two bright markets connected by blue-shuttered vaults.")
        };
        internal static LiteArena Find(string id) { return Added.FirstOrDefault(a => a.Id == id); }
        internal static bool IsAdded(string id) { return Find(id) != null; }
        internal static IEnumerable<string> MapIds()
        { yield return "bunker"; yield return "colditz"; foreach(var arena in Added) yield return arena.Id; }

        internal static void RegisterPreviewArt(NativeContent content)
        {
            foreach(var arena in Added)
                content.Assets["arenaPreview_"+arena.Id] = "assets/deathmatch/"+arena.Id+"-landmark.jpg";
        }

        internal static void Install(NativeContent content, LiteArena arena, string root)
        {
            string file = Path.Combine(root, "content", "deathmatch", arena.Id + ".arena");
            string[][] rows = File.ReadAllLines(file).Where(s => s.Length != 0 && (s[0]!='#' || s.StartsWith("#site|", StringComparison.Ordinal))).Select(s => s.Split('|')).ToArray();
            if (rows.Length < 4 || rows[0][0] != "DHL-ARENA-1") throw new InvalidDataException("Invalid arena " + arena.Id);
            int width = Num(rows[0][1]), height = Num(rows[0][2]);
            if (width < 16 || width > 84 || height < 16 || height > 64) throw new InvalidDataException("Arena dimensions out of bounds.");
            content.MapId = arena.Id;
            content.HasAuthoredDeathmatchSpawns = true;
            content.MapW = width; content.MapH = height;
            content.BaseMap = new int[width,height];
            content.ArenaWallArt = new int[width,height];
            content.ArenaFloorArt = new int[width,height];
            content.ArenaWallHeights = new double[width,height];
            content.Rooms.Clear(); content.Spawns.Clear(); content.Doors.Clear(); content.Props.Clear();
            content.WallBuys.Clear(); content.Perks.Clear(); content.Traps.Clear(); content.SpawnHoles.Clear();
            content.WallWindows.Clear(); content.MysteryBox = new BoxDef { X=-40,Y=-40 };
            content.AmmoBox = new BoxDef { X=-40,Y=-40 }; content.PowerSwitch = new PointF(-40,-40);
            content.Assets["textureAtlas"] = "assets/deathmatch/" + arena.Id + ".jpg";
            content.StartRoomId = "arena_circuit"; content.StartRoomName = arena.Name;
            for(int y=0;y<height;y++) for(int x=0;x<width;x++)
            {
                content.BaseMap[x,y] = 1;
                content.ArenaWallArt[x,y] = 32;
                content.ArenaWallHeights[x,y] = 1.36;
            }
            foreach(var r in rows.Skip(1))
            {
                switch(r[0])
                {
                    case "zone":
                        content.Rooms.Add(new RoomDef { Id=r[1], Name=r[2], X=Num(r[3]), Y=Num(r[4]),
                            W=Num(r[5]), H=Num(r[6]), WallTex=Num(r[7]), FloorTex=Num(r[8]), FloorNightTex=Num(r[8]),
                            FloorA=Color.FromArgb(98,100,95), FloorB=Color.FromArgb(61,64,59),
                            CeilA=Color.FromArgb(64,68,71), CeilB=Color.FromArgb(91,95,94), Exterior=r[9]=="out" });
                        break;
                    case "floor":
                    case "block":
                        int sx=Num(r[1]), sy=Num(r[2]), ex=sx+Num(r[3]), ey=sy+Num(r[4]);
                        if(sx<1||sy<1||ex>=width||ey>=height)throw new InvalidDataException("Arena shape overhang in "+arena.Id);
                        for(int y=sy;y<ey;y++)for(int x=sx;x<ex;x++)
                        {
                            content.BaseMap[x,y] = r[0]=="floor"?0:1;
                            if(r[0]=="block"){
                                content.ArenaWallArt[x,y]=Num(r[5]); content.ArenaWallHeights[x,y]=Real(r[6]);
                            }
                        }
                        break;
                    case "surface":
                        int px=Num(r[1]), py=Num(r[2]), art=Num(r[3]);
                        if(!content.IsInside(px,py) || content.BaseMap[px,py]!=0 || art<32 || art>47)
                            throw new InvalidDataException("Invalid floor detail in "+arena.Id);
                        content.ArenaFloorArt[px,py]=art;
                        break;
                    case "#site":
                        content.ArenaSites.Add(new PointF((float)Real(r[1]),(float)Real(r[2])));
                        break;
                    case "spawn":
                        content.Spawns.Add(new SpawnDef { X=Real(r[1]), Y=Real(r[2]), Room=content.StartRoomId });
                        break;
                    case "light":
                        content.ArenaSkyTop = ColorTranslator.FromHtml(r[1]);
                        content.ArenaSkyBottom = ColorTranslator.FromHtml(r[2]);
                        break;
                    default: throw new InvalidDataException("Unknown arena directive "+r[0]);
                }
            }
            if(content.Rooms.Count==0||content.Spawns.Count<12)throw new InvalidDataException("Incomplete arena "+arena.Id);
            if (content.ArenaSites.Count != 2 || content.ArenaSites.Exists(site =>
                !content.IsInside((int)site.X, (int)site.Y) || content.BaseMap[(int)site.X,(int)site.Y]!=0 ||
                content.Spawns.Exists(p => Math.Pow(p.X-site.X,2)+Math.Pow(p.Y-site.Y,2)<64)))
                throw new InvalidDataException("Invalid objective in "+arena.Id);
            content.PlayerStartX=content.Spawns[0].X;content.PlayerStartY=content.Spawns[0].Y;
            content.PlayerStartAngle=0.0;
        }
        private static int Num(string s) { return int.Parse(s, CultureInfo.InvariantCulture); }
        private static double Real(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
    }
}
