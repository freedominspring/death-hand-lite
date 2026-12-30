using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void ExportLiteSurfaces(string directory)
        {
            directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(directory);
            using (var form = new GameForm(true, new Profile(), deferTestAssets: true))
            {
                form.running = true;
                form.paused = form.gameOver = false;
                foreach (string mapId in LiteArenaPack.MapIds())
                {
                    form.content = NativeContent.Load(mapId);
                    if (form.content.MapId != mapId || form.content.Rooms.Count == 0)
                        throw new InvalidDataException("Expected authored content for " + mapId);
                    form.BuildRenderTextureCaches();
                    var faces = mapId == "colditz" ? form.CastleWorldFaces() : new List<CastleWorldFace>();
                    using (var writer = new BinaryWriter(new FileStream(Path.Combine(directory, mapId + ".dhs"),
                        FileMode.Create, FileAccess.Write, FileShare.None), Encoding.UTF8))
                    {
                        bool stadium = form.content.HasAuthoredDeathmatchSpawns;
                        writer.Write(new byte[] { (byte)'D', (byte)'H', (byte)'S', stadium ? (byte)'2' : (byte)'1' });
                        writer.Write(form.content.MapW);
                        writer.Write(form.content.MapH);
                        writer.Write(form.content.PlayerStartX);
                        writer.Write(form.content.PlayerStartY);
                        writer.Write(form.content.PlayerStartAngle);
                        writer.Write(form.content.Rooms.Count);
                        writer.Write(form.content.Doors.Count);
                        writer.Write(faces.Count);
                        if(stadium) {
                            writer.Write(form.content.ArenaSkyTop.ToArgb());
                            writer.Write(form.content.ArenaSkyBottom.ToArgb());
                        }
                        foreach (RoomDef room in form.content.Rooms)
                        {
                            byte[] key = Encoding.UTF8.GetBytes(room.Id);
                            writer.Write(key.Length);
                            writer.Write(key);
                        }
                        for (int y = 0; y < form.content.MapH; y++)
                            for (int x = 0; x < form.content.MapW; x++)
                            {
                                int i = form.RenderCellIndex(x, y);
                                writer.Write(form.content.BaseMap[x, y]);
                                writer.Write(form.content.Rooms.IndexOf(form.roomCellCache[i]));
                                writer.Write(form.floorTextureDayCache[i]);
                                writer.Write(form.floorTextureNightCache[i]);
                                writer.Write(form.ceilingTextureCache[i]);
                                writer.Write(form.wallTextureCache[i]);
                                writer.Write((byte)(form.exteriorCellCache[i] ? 1 : 0));
                                if(stadium) writer.Write((float)form.content.ArenaWallHeights[x,y]);
                            }
                        foreach (DoorDef door in form.content.Doors)
                        {
                            writer.Write(door.X); writer.Write(door.Y); writer.Write(door.W); writer.Write(door.H);
                        }
                        foreach (CastleWorldFace face in faces)
                        {
                            foreach (double v in face.Vertices) writer.Write(v);
                            writer.Write(face.Day.ToArgb()); writer.Write(face.Night.ToArgb());
                            writer.Write(face.Shade); writer.Write(face.Alpha);
                            writer.Write(face.U); writer.Write(face.V);
                            writer.Write(face.Detail == "roof" ? (byte)1 : face.Detail == "gate" ? (byte)2 : (byte)0);
                        }
                    }
                    Console.WriteLine("{0}: {1}x{2}, {3} rooms, {4} door footprints, {5} castle surfaces",
                        mapId, form.content.MapW, form.content.MapH, form.content.Rooms.Count, form.content.Doors.Count, faces.Count);
                }
                form.timer.Dispose();
                form.assets.Dispose();
                form.performance.Dispose();
                form.drawCache.Dispose();
            }
        }

        internal static void ExportLiteWallReference(string directory)
        {
            Directory.CreateDirectory(directory);
            using (var form = new GameForm(true, deferTestAssets: true))
            {
                var format = CultureInfo.InvariantCulture;
                var headings = new[,] { { 1.0, 0.0 }, { -1.0, 0.0 }, { 0.0, 1.0 }, { 0.0, -1.0 },
                    { 1.0, 1.0 }, { -1.0, -1.0 }, { 0.8, -0.6 }, { -0.6, 0.8 }, { 0.000001, 1.0 } };
                foreach (string mapId in new[] { "bunker", "colditz" })
                {
                    form.content = NativeContent.Load(mapId);
                    if (form.content.MapId != mapId || form.content.Rooms.Count == 0)
                        throw new InvalidDataException("Expected authored content for " + mapId);
                    form.RebuildWorldState();
                    form.BuildRenderTextureCaches();
                    using (var output = new StreamWriter(Path.Combine(directory, mapId + ".walls"), false, new UTF8Encoding(false)))
                    {
                        output.WriteLine("DHW1");
                        for (int state = 0; state < 4; state++)
                        {
                            output.WriteLine("doors " + state);
                            for (int i = 0; i < form.worldDoors.Count; i++)
                                form.worldDoors[i].Open = state == 1 || (state >= 2 && i % 2 == state % 2);
                            form.InvalidateRoomUnlockCache();
                            for (int y = -1; y <= form.content.MapH; y++)
                            {
                                for (int x = -1; x <= form.content.MapW; x++)
                                {
                                    int tile = form.TileAt(x, y);
                                    output.WriteLine(string.Format(format, "tile {0} {1} {2}", x, y, tile));
                                    if (tile != 0) continue;
                                    for (int sample = 0; sample < 4; sample++)
                                    {
                                        double px = x + (sample % 2 == 0 ? 0.125 : 0.875);
                                        double py = y + (sample / 2 == 0 ? 0.125 : 0.875);
                                        double radius = sample % 2 == 0 ? 0.20 : 0.05;
                                        output.WriteLine(string.Format(format, "block {0:R} {1:R} {2:R} {3}",
                                            px, py, radius, form.TileBlockedAt(px, py, radius) ? 1 : 0));
                                    }
                                    if ((x + 2 * y) % 9 == 0)
                                        WriteLiteWallRays(form, output, headings, x + 0.5, y + 0.5);
                                }
                            }
                            double spawnX = form.content.PlayerStartX;
                            double spawnY = form.content.PlayerStartY;
                            if (form.TileBlockedAt(spawnX, spawnY, 0.20))
                                throw new InvalidDataException("Blocked reference spawn for " + mapId);
                            WriteLiteWallRays(form, output, headings, spawnX, spawnY);
                        }
                        form.WriteLitePlaneSamples(output);
                    }
                }
                form.timer.Dispose();
                form.assets.Dispose();
                form.performance.Dispose();
                form.drawCache.Dispose();
            }
        }

        private static void WriteLiteWallRays(GameForm form, StreamWriter output, double[,] headings, double x, double y)
        {
            for (int i = 0; i < headings.GetLength(0); i++)
            {
                double dx = headings[i, 0];
                double dy = headings[i, 1];
                RayHit hit = form.CastRayFromDirection(dx, dy, x, y);
                output.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "ray {0:R} {1:R} {2:R} {3:R} {4} {5} {6} {7} {8:R} {9:R} {10:R} {11:R}",
                    x, y, dx, dy, hit.Tile, hit.TileX, hit.TileY, hit.Side, hit.Distance,
                    hit.WorldX, hit.WorldY, hit.Offset));
            }
        }

        private void WriteLitePlaneSamples(StreamWriter output)
        {
            const int sampleWidth = 96;
            const int sampleHeight = 54;
            floorBufferWidth = sampleWidth;
            floorBufferHeight = sampleHeight;
            var format = CultureInfo.InvariantCulture;
            for (int y = 0; y < content.MapH; y++)
                for (int x = 0; x < content.MapW; x++)
                {
                    if (TileAt(x, y) != 0) continue;
                    bool exterior = RenderRoomForCell(x, y).Exterior;
                    bool boundary = (x + 1 < content.MapW && exterior != RenderRoomForCell(x + 1, y).Exterior)
                        || (y + 1 < content.MapH && exterior != RenderRoomForCell(x, y + 1).Exterior);
                    if (!boundary && (13 * x + 11 * y) % 77 != 0) continue;
                    renderCameraX = x + 0.4375;
                    renderCameraY = y + 0.5625;
                    for (int p = 0; p < 2; p++)
                    {
                        double yaw = p == 0 ? 0.73 : -2.38;
                        double fov = p == 0 ? Fov : Math.PI / 4.4;
                        int horizon = RenderHeight / 2 + (p == 0 ? 9 : -13);
                        PrepareFloorRowCaches(horizon, Math.Cos(yaw - fov / 2.0), Math.Sin(yaw - fov / 2.0),
                            Math.Cos(yaw + fov / 2.0), Math.Sin(yaw + fov / 2.0), !exterior);
                        output.WriteLine(string.Format(format, "plane {0:R} {1:R} {2:R} {3:R} {4} {5} {6} {7} {8}",
                            renderCameraX, renderCameraY, yaw, fov, RenderHeight, horizon, sampleWidth, sampleHeight, exterior ? 0 : 1));
                        for (int sy = 0; sy < sampleHeight; sy++)
                            for (int sx = 0; sx < sampleWidth; sx += 7)
                            {
                                byte mode = floorRowModeCache[sy];
                                if (mode == 0) { output.WriteLine("skip " + sx + " " + sy); continue; }
                                double wx = floorRowStartXCache[sy] + sx * floorRowStepXCache[sy];
                                double wy = floorRowStartYCache[sy] + sx * floorRowStepYCache[sy];
                                int cellX = FastFloor(wx);
                                int cellY = FastFloor(wy);
                                int day, night;
                                if (!content.IsInside(cellX, cellY)) day = night = -3;
                                else if (mode == 1)
                                {
                                    day = CachedFloorTexture(cellX, cellY, false);
                                    night = CachedFloorTexture(cellX, cellY, true);
                                }
                                else if (RenderRoomForCell(cellX, cellY).Exterior) day = night = -2;
                                else day = night = CachedCeilingTexture(cellX, cellY);
                                output.WriteLine(string.Format(format, "sample {0} {1} {2} {3:R} {4:R} {5} {6}",
                                    sx, sy, mode, wx, wy, day, night));
                            }
                    }
                }
        }
    }
}
