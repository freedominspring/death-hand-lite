using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class SmpBlockHit
    {
        internal int X, Y, Z, Block, PlaceX, PlaceY, PlaceZ;
        internal bool HasPlace;
    }

    internal static class SmpVoxelRay
    {
        // Grid traversal returns the actual adjacent face, including negative coordinates.
        internal static SmpBlockHit Cast(Func<int, int, int, int> block, double ox, double oy, double oz, double dx, double dy, double dz, double reach)
        {
            int x = (int)Math.Floor(ox), y = (int)Math.Floor(oy), z = (int)Math.Floor(oz);
            int px = x, py = y, pz = z;
            double tx = Boundary(ox, dx), ty = Boundary(oy, dy), tz = Boundary(oz, dz), distance = 0;
            double sx = dx == 0 ? double.PositiveInfinity : Math.Abs(1 / dx);
            double sy = dy == 0 ? double.PositiveInfinity : Math.Abs(1 / dy);
            double sz = dz == 0 ? double.PositiveInfinity : Math.Abs(1 / dz);
            bool moved = false;
            for (int steps = 0; steps < 128 && distance <= reach; steps++)
            {
                int id = block(x, y, z);
                if (id != 0) return new SmpBlockHit { X = x, Y = y, Z = z, Block = id, PlaceX = px, PlaceY = py, PlaceZ = pz, HasPlace = moved };
                px = x; py = y; pz = z; moved = true;
                if (tx <= ty && tx <= tz) { distance = tx; tx += sx; x += Math.Sign(dx); }
                else if (ty <= tz) { distance = ty; ty += sy; y += Math.Sign(dy); }
                else { distance = tz; tz += sz; z += Math.Sign(dz); }
            }
            return null;
        }
        private static double Boundary(double origin, double direction)
        {
            if (Math.Abs(direction) < 0.000000001) return double.PositiveInfinity;
            return (Math.Floor(origin) + (direction > 0 ? 1 : 0) - origin) / direction;
        }
        internal static void SelfTest()
        {
            SmpBlockHit hit = Cast((x,y,z) => x == -3 ? 3 : 0, 0.5, 2.5, 0.5, -1, 0, 0, 7.2);
            if (hit == null || hit.X != -3 || hit.PlaceX != -2 || !hit.HasPlace) throw new Exception("Negative ray face");
            hit = Cast((x,y,z) => x == 2 && z == 2 ? 3 : 0, 0.5, 2.5, 0.5, 0.7071, 0, 0.7071, 7.2);
            if (hit == null || Math.Abs(hit.X-hit.PlaceX)+Math.Abs(hit.Y-hit.PlaceY)+Math.Abs(hit.Z-hit.PlaceZ) != 1) throw new Exception("Diagonal placement was not face-adjacent");
            hit = Cast((x,y,z) => y == 0 ? 3 : 0, 0.5, 3.5, 0.5, 0, -1, 0, 7.2);
            if (hit == null || hit.Y != 0 || hit.PlaceY != 1) throw new Exception("Downward ray failed");
            if (Cast((x,y,z) => x == 9 ? 3 : 0, 0.5, 2.5, 0.5, 1, 0, 0, 7.2) != null) throw new Exception("Ray exceeded reach");
            Console.WriteLine("SMP voxel ray: negative cells, corner adjacency, downward digging and reach PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private SmpVoxelRaster smpVoxelRaster;
        private readonly SmpMiningCharge smpMining = new SmpMiningCharge();
        private bool smpEditPending;
        private bool smpMineBeginPending;
        private string smpMineToken = "", smpMineTarget = "";
        private int smpMineGeneration;
        private double smpMineDuration = 1;
        private long smpMineLastTick;
        private double smpMineLostTime;
        private int smpHotbarSlot;
        private readonly string[] smpHotbar = new string[] { "", "", "block_dirt", "block_stone", "block_wood_log", "block_wood_planks", "block_castle_stone", "", "" };

        private int SmpHorizon()
        {
            return (int)(RenderHeight * 0.5 + Math.Tan(ExplorationSmpPitchRadians()) * RenderWidth / (2 * Math.Tan(ExplorationSmpVoxelFovRadians * 0.5)));
        }

        private static string SmpBlockDisplayName(int block)
        {
            string[] names = { "Air", "Grass", "Dirt", "Stone", "Concrete", "Castle Stone", "Forest Loam", "Futurist Alloy", "Alien Crystal", "Bedrock", "Timber", "Iron Ore", "Coal Ore", "Wood Planks" };
            return block >= 0 && block < names.Length ? names[block] : "Placed utility";
        }

        private bool DrawSmpHeldBuildBlock(Graphics g)
        {
            if (smpHotbarSlot < 2 || explorationSmpHeldActionTimer > 0 || smpVoxelRaster == null || !smpVoxelRaster.Available) return false;
            NativeSmpInventoryItem item = explorationSmpInventory == null ? null : explorationSmpInventory.SelectedItem();
            if (item == null || item.Quantity <= 0 || item.PlaceBlockId < 1 || item.PlaceBlockId > 13) return false;
            smpVoxelRaster.DrawHeldBlock(g, item.PlaceBlockId, RenderWidth, RenderHeight);
            return true;
        }

        private void RunSmpVoxelVisualCheck(string output, string edition)
        {
            ResetSmpBlockFeedback();
            using (NativeAudio verifyAudio = new NativeAudio())
            {
                verifyAudio.Enabled = false;
                var sounds = new System.Collections.Generic.HashSet<string>();
                foreach (string material in new[] { "soil", "stone", "wood", "metal", "crystal" })
                foreach (string action in new[] { "dig", "break", "place", "step" })
                {
                    string sound = SmpBlockFeedback.Fallback(material, action);
                    if (!verifyAudio.HasSoundFile(sound)) throw new Exception("Packaged SMP foley missing: " + sound);
                    sounds.Add(sound);
                }
                Console.WriteLine("SMP packaged material foley: " + verifyAudio.VerifySoundDecoding(sounds) + " files decoded by Windows MCI PASS");
            }
            // Paired samples keep machine load from masquerading as a renderer improvement.
            double textured = 0, fallback = 0;
            using (Graphics g = Graphics.FromImage(frame))
            {
                for (int i = 0; i < 16; i++)
                {
                    smpVoxelRaster.Enabled = i % 2 == 0;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    DrawExplorationSmpWorld(g);
                    if (i >= 4) { if (smpVoxelRaster.Enabled) textured += watch.Elapsed.TotalMilliseconds; else fallback += watch.Elapsed.TotalMilliseconds; }
                }
                smpVoxelRaster.Enabled = true;
                Console.WriteLine("SMP paired world CPU render: textured=" + (textured / 6).ToString("F1") + "ms previous flat=" + (fallback / 6).ToString("F1") + "ms");
                foreach (int w in new int[] { 640, 960 })
                {
                    activeRenderWidth = w; activeRenderHeight = w * 9 / 16;
                    SelectSmpHotbar(2);
                    explorationSmpPitch = -0.8;
                    UpdateExplorationSmpTarget();
                    DrawExplorationSmpWorld(g); DrawExplorationSmpHeldItem(g); DrawExplorationSmpHud(g);
                    using (Bitmap viewport = frame.Clone(new Rectangle(0, 0, RenderWidth, RenderHeight), frame.PixelFormat))
                        viewport.Save(System.IO.Path.Combine(output, "smp_building_" + edition + "_" + w + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    if (w == 960 && explorationSmpHasPlaceTarget)
                    {
                        smpBlockFx.Spawn(3, explorationSmpPlaceWorldX+0.5, explorationSmpPlaceWorldY+0.5, explorationSmpPlaceWorldZ+0.5, true);
                        for (int shot=0; shot<3; shot++)
                        {
                            smpBlockFx.Update(0.12, SmpCollisionBlock);
                            DrawExplorationSmpWorld(g); DrawExplorationSmpHeldItem(g); DrawExplorationSmpHud(g);
                            using (Bitmap viewport = frame.Clone(new Rectangle(0,0,RenderWidth,RenderHeight),frame.PixelFormat))
                                viewport.Save(System.IO.Path.Combine(output,"smp_debris_"+edition+"_"+shot+".png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    double startYaw=explorationSmpYaw,startX=explorationSmpX;
                    double worst=0;
                    foreach(double angle in new[]{-SmpCamera.MaxPitch,-0.7,0,0.7,SmpCamera.MaxPitch})
                    {
                        explorationSmpPitch=0;
                        ApplySmpLook(0,angle);
                        if(Math.Abs(ExplorationSmpPitchRadians()-angle)>0.000001) throw new Exception("Input pitch depends on viewport size");
                        for(int step=0;step<3;step++) {
                            explorationSmpYaw=startYaw+step*0.06; explorationSmpX=startX+step*0.08;
                            var timer=System.Diagnostics.Stopwatch.StartNew();
                            UpdateExplorationSmpTarget(); DrawExplorationSmpWorld(g);
                            if(step>0) worst=Math.Max(worst,timer.Elapsed.TotalMilliseconds);
                        }
                        if(w==960) using(Bitmap viewport=frame.Clone(new Rectangle(0,0,RenderWidth,RenderHeight),frame.PixelFormat))
                            viewport.Save(System.IO.Path.Combine(output,"smp_camera_"+edition+"_"+Math.Round(angle*180/Math.PI).ToString(CultureInfo.InvariantCulture)+".png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                    explorationSmpYaw=startYaw; explorationSmpX=startX;
                    Console.WriteLine("SMP camera move/turn/pitch sweep "+w+"px: worst warm world "+worst.ToString("F1")+"ms (CPU fixture)");

                }
                activeRenderWidth = BaseRenderWidth; activeRenderHeight = BaseRenderHeight;
                explorationSmpPitch = 0; SelectSmpHotbar(0);
            }
            Console.WriteLine("SMP visual: 640/960 hotbar, building preview, held block and extreme pitch frames PASS");
        }

        private string SmpToolItemId()
        {
            string tool = explorationSmpTargetBlockId == 31 || explorationSmpTargetBlockId == 34 ? "axe" :
                SmpHeldActionKindForBlock(explorationSmpTargetBlockId);
            return tool == "shovel" ? "tool_metal_shovel" : tool == "axe" ? "tool_axe" : SmpInventoryHasUsableItem("tool_iron_pick") ? "tool_iron_pick" : "tool_stone_pick";
        }

        private bool SmpBuildFits(int x, int y, int z)
        {
            return SmpKnownBlock(x, y, z) && SmpCollisionBlock(x, y, z) == 0 && !(x + 1 > explorationSmpX - ExplorationSmpPlayerRadius && x < explorationSmpX + ExplorationSmpPlayerRadius &&
                z + 1 > explorationSmpZ - ExplorationSmpPlayerRadius && z < explorationSmpZ + ExplorationSmpPlayerRadius && y + 1 > explorationSmpY - 1 && y < explorationSmpY + 0.65);
        }

        private void ResetSmpVoxelInput()
        {
            CancelSmpMining(); smpMineBeginPending = false; smpEditPending = false; smpHotbarSlot = 0; fireHeld = false;
            smpBuildMouseHeld = false; smpPlaceRepeat = 0; smpRequireAuthoritativeTerrain = smpAwaitingGround = false; smpJumpInput.Reset();
            ResetSmpWeapons();
        }

        private void CancelSmpMining()
        {
            smpMining.Reset(); smpMineToken = ""; smpMineTarget = ""; smpMineGeneration++; smpToolImpactTimer = 0; smpMineLostTime = 0;
        }

        private void SelectSmpHotbar(int slot)
        {
            CancelSmpMining();
            smpReloadRequestedWeapon = "";
            smpHotbarSlot = ((slot % 9) + 9) % 9;
            explorationSmpCombatMode = smpHotbarSlot == 0;
            if (!explorationSmpCombatMode) { smpAimHeld = false; smpAimMouseHeld = false; }
            explorationSmpHeldActionTimer = 0;
            if (explorationSmpInventory != null && smpHotbarSlot >= 2)
                explorationSmpInventory.SelectedItemId = string.IsNullOrEmpty(smpHotbar[smpHotbarSlot]) ? "__empty_hotbar" : smpHotbar[smpHotbarSlot];
        }

        private void PinSmpSelectedBuildItem()
        {
            NativeSmpInventoryItem item = explorationSmpInventory == null ? null : explorationSmpInventory.SelectedItem();
            if (item == null) return;
            int index = Array.IndexOf(smpHotbar, item.ItemId);
            if (index < 2) { index = smpHotbarSlot >= 2 ? smpHotbarSlot : 8; smpHotbar[index] = item.ItemId; }
            SelectSmpHotbar(index);
        }

        private void UpdateSmpVoxelActions(double dt, bool acceptsInput)
        {
            smpPlaceRepeat = Math.Max(0, smpPlaceRepeat - dt);
            smpMiningHintCooldown = Math.Max(0, smpMiningHintCooldown - dt);
            bool placing = acceptsInput && !explorationSmpCombatMode && (smpBuildMouseHeld || KeyboardActionDown("aim") ||
                (ControllerUsable() && controllerState.LeftTrigger > .18));
            if (!acceptsInput) smpBuildMouseHeld = false;
            if (placing)
            {
                CancelSmpMining();
                if (!smpEditPending && explorationSmpEditCooldown <= 0 && smpPlaceRepeat <= 0 &&
                    explorationSmpHasPlaceTarget && SmpBuildFits(explorationSmpPlaceWorldX, explorationSmpPlaceWorldY, explorationSmpPlaceWorldZ))
                {
                    smpPlaceRepeat = .18;
                    PlaceExplorationSmpTargetBlock();
                }
                return;
            }
            bool held = acceptsInput && (fireHeld || KeyboardActionDown("fire") || (ControllerUsable() && controllerState.RightTrigger > .18));
            if (!acceptsInput || explorationSmpCombatMode || explorationSmpHealth <= 0)
            {
                CancelSmpMining();
                if (held && explorationSmpCombatMode && !smpEditPending && explorationSmpHealth > 0) AttackExplorationSmpNearestEnemy();
                return;
            }
            // Brief aim loss pauses the same ticket, never transfers work to another cell.
            if (!held || !explorationSmpHasTarget)
            {
                smpMineLostTime += dt;
                smpMineLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
                if (smpMineLostTime > .12) CancelSmpMining();
                return;
            }
            smpMineLostTime = 0;
            if (smpEditPending || explorationSmpEditCooldown > 0) { smpMineLastTick = System.Diagnostics.Stopwatch.GetTimestamp(); return; }
            if (explorationSmpTargetBlockId == 9 || (explorationSmpTargetBlockId < 20 && !SmpInventoryHasUsableItem(SmpToolItemId())))
            {
                CancelSmpMining();
                if (smpMiningHintCooldown <= 0)
                {
                    SetMessage(explorationSmpTargetBlockId == 9 ? "Bedrock cannot be mined." : "A usable tool is required.", 1.1);
                    smpMiningHintCooldown = 1.3;
                }
                return;
            }
            string target = explorationSmpTargetWorldX + ":" + explorationSmpTargetWorldY + ":" + explorationSmpTargetWorldZ + ":" + explorationSmpTargetBlockId;
            if (smpMineTarget != target)
            {
                CancelSmpMining(); smpMineTarget = target;
                smpMineDuration = SmpMiningCharge.Duration(explorationSmpTargetBlockId, SmpToolItemId());
                smpMineLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double elapsed = Math.Max(0, (now - smpMineLastTick) / (double)System.Diagnostics.Stopwatch.Frequency);
            smpMineLastTick = now;
            bool done = smpMining.Advance(true, explorationSmpTargetWorldX, explorationSmpTargetWorldY, explorationSmpTargetWorldZ,
                explorationSmpTargetBlockId, smpMineDuration, elapsed);
            if (explorationSmpHeldActionTimer <= 0)
            {
                TriggerExplorationSmpHeldAction(SmpHeldActionKindForBlock(explorationSmpTargetBlockId), .32);
                smpToolImpactTimer = .12;
            }
            if (string.IsNullOrEmpty(smpMineToken))
            {
                if (smpMineBeginPending) return;
                int generation = smpMineGeneration;
                int cx = explorationSmpTargetChunkX, cy = explorationSmpTargetChunkY, cz = explorationSmpTargetChunkZ;
                int lx = explorationSmpTargetLocalX, ly = explorationSmpTargetLocalY, lz = explorationSmpTargetLocalZ;
                var movement = CaptureSmpMovement();
                smpMineBeginPending = QueueExplorationSmpRequest("command", client => client.ExplorationSmpEditBlock(cx, cy, cz, lx, ly, lz, 0, "", "", true, movement), delegate(NativeServerResult result)
                {
                    smpMineBeginPending = false;
                    if (generation != smpMineGeneration) return;
                    if (!result.Ok || string.IsNullOrEmpty(result.SmpMiningToken))
                    {
                        CancelSmpMining(); explorationSmpEditCooldown = .7;
                        ApplyExplorationSmpResult(result);
                        SetMessage(FirstNonEmpty(result.Error, "Cannot start mining."), 1.2); return;
                    }
                    smpMineToken = result.SmpMiningToken;
                    smpMineDuration = Math.Max(.1, result.SmpMiningDurationMs / 1000.0);
                    smpMining.SetDuration(smpMineDuration);
                    ApplyExplorationSmpResult(result);
                });
                return;
            }
            if (done) BreakExplorationSmpTargetBlock();
        }

        private void DrawSmpPlacementPreview(Graphics g, Rectangle view, int horizon)
        {
            if (explorationSmpCombatMode || !explorationSmpHasPlaceTarget || smpHotbarSlot < 2) return;
            NativeSmpInventoryItem item = explorationSmpInventory == null ? null : explorationSmpInventory.SelectedItem();
            if (item == null || item.Quantity <= 0) return;
            double x = explorationSmpPlaceWorldX, y = explorationSmpPlaceWorldY, z = explorationSmpPlaceWorldZ;
            bool valid = SmpBuildFits((int)x, (int)y, (int)z);
            double[][] planes = new double[][] {
                new double[] { x,y+1,z,x+1,y+1,z,x+1,y+1,z+1,x,y+1,z+1 },
                new double[] { x,y,z,x+1,y,z,x+1,y,z+1,x,y,z+1 },
                new double[] { x,y,z,x,y+1,z,x,y+1,z+1,x,y,z+1 },
                new double[] { x+1,y,z,x+1,y+1,z,x+1,y+1,z+1,x+1,y,z+1 },
                new double[] { x,y,z,x+1,y,z,x+1,y+1,z,x,y+1,z },
                new double[] { x,y,z+1,x+1,y,z+1,x+1,y+1,z+1,x,y+1,z+1 } };
            using (Pen edge = new Pen(valid ? Color.FromArgb(200, 120, 229, 190) : Color.FromArgb(210, 240, 89, 75), 1.5f))
            {
                foreach (double[] plane in planes)
                {
                    double depth,min,max; PointF[] p=null;
                    if(smpFaceProjector.Project(CurrentSmpCamera(),new SmpVector(plane[0],plane[1],plane[2]),new SmpVector(plane[3],plane[4],plane[5]),
                        new SmpVector(plane[6],plane[7],plane[8]),new SmpVector(plane[9],plane[10],plane[11]),ref p,out depth,out min,out max)>0) g.DrawPolygon(edge,p);
                }
            }
        }

        private string SmpCombatItemId()
        {
            return smpEquippedWeapon;
        }

        private void DrawSmpHotbar(Graphics g)
        {
            // Stable item slots do not shuffle when a stack reaches zero or a reply arrives.
            if (explorationSmpInventory != null)
                foreach (NativeSmpInventoryItem item in explorationSmpInventory.Items)
                    if (item.Placeable && item.Quantity > 0 && Array.IndexOf(smpHotbar, item.ItemId) < 0)
                        for (int i = 2; i < 9; i++) if (string.IsNullOrEmpty(smpHotbar[i])) { smpHotbar[i] = item.ItemId; break; }
            int size = Math.Min(60, (RenderWidth - 32) / 9), total = size * 9, left = (RenderWidth - total) / 2, top = RenderHeight - size - 22;
            Brush text = drawCache.Brush(HtmlText()), gold = drawCache.Brush(HtmlGold());
            string selectedLabel = "Tools";
            for (int i = 0; i < 9; i++)
            {
                string id = i == 0 ? SmpCombatItemId() : i == 1 ? SmpToolItemId() : smpHotbar[i];
                NativeSmpInventoryItem item = explorationSmpInventory == null ? null : explorationSmpInventory.Find(id);
                bool selected = i == smpHotbarSlot, available = item != null && item.Quantity > 0;
                Rectangle box = new Rectangle(left + i * size + 2, top, size - 4, size);
                g.FillRectangle(drawCache.Brush(Color.FromArgb(220, 18, 23, 25)), box);
                g.DrawRectangle(drawCache.Pen(selected ? HtmlGold() : Color.FromArgb(120, 130, 140, 141), selected ? 2 : 1), box);
                RectangleF icon = new RectangleF(box.X + 6, box.Y + 8, box.Width - 12, size - 20);
                if (!string.IsNullOrEmpty(id)) DrawExplorationSmpItemIconFrame(g, id, ExplorationSmpItemIconFrame(id), icon, available ? 1f : 0.28f);
                DrawClippedText(g, (i + 1).ToString(), drawCache.Font(8f, FontStyle.Bold), text, new RectangleF(box.X + 4, box.Y + 2, 20, 14), StringAlignment.Near);
                string count = available ? (i == 1 ? "TOOLS" : item.MaxDurability > 0 ? "" : item.Quantity.ToString()) : "0";
                if (i == 0 && available)
                {
                    string action = ExplorationSmpCombatActionKind();
                    count = action.Contains("sword") ? "" : item.Weapon == null ? "" : SmpPredictedMagazine(item).ToString();
                }
                DrawClippedText(g, count, drawCache.Font(8f, FontStyle.Bold), text, new RectangleF(box.X + 2, box.Bottom - 17, box.Width - 5, 14), StringAlignment.Far);
                if (available && item.MaxDurability > 0)
                    g.FillRectangle(drawCache.Brush(Color.FromArgb(104, 196, 130)), box.X + 5, box.Bottom - 4, (float)((box.Width - 10) * Clamp(item.Durability / (double)item.MaxDurability, 0, 1)), 2);
                if (selected) selectedLabel = i == 1 ? "Tools - " + (item == null ? "Missing tool" : item.Label) : item == null ? (string.IsNullOrEmpty(id) ? "Empty slot" : id.Replace("block_", "").Replace('_', ' ')) : item.Label;
            }
            int half = total / 2 - 9;
            g.FillRectangle(drawCache.Brush(Color.FromArgb(210, 13, 18, 20)), left, top - 50, total, 46);
            DrawClippedText(g, SmpWeaponLabel(selectedLabel), drawCache.Font(10f, FontStyle.Bold), gold, new RectangleF(left, top - 49, total, 19), StringAlignment.Center);
            DrawClippedText(g, "Health " + explorationSmpHealth + "/" + explorationSmpMaxHealth, drawCache.Font(8.5f, FontStyle.Bold), text, new RectangleF(left + 5, top - 28, half, 16), StringAlignment.Near);
            DrawClippedText(g, "Magic " + explorationSmpMagic + "/" + explorationSmpMaxMagic, drawCache.Font(8.5f, FontStyle.Bold), text, new RectangleF(left + half + 14, top - 28, half, 16), StringAlignment.Far);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(220, 66, 58)), left + 4, top - 9, (float)(half * Clamp(explorationSmpHealth / (double)Math.Max(1, explorationSmpMaxHealth), 0, 1)), 4);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(65, 170, 225)), left + half + 14, top - 9, (float)(half * Clamp(explorationSmpMagic / (double)Math.Max(1, explorationSmpMaxMagic), 0, 1)), 4);
            if (smpMining.Progress > 0 || smpEditPending)
            {
                float x = RenderWidth / 2f - 80, y = RenderHeight / 2f + 42;
                g.FillRectangle(drawCache.Brush(Color.FromArgb(220, 12, 17, 19)), x, y, 160, 18);
                g.FillRectangle(gold, x, y + 15, (float)(160 * smpMining.Progress), 3);
                DrawClippedText(g, smpEditPending ? "Syncing block..." : "Mining " + (int)(smpMining.Progress * 100) + "%", drawCache.Font(8f, FontStyle.Bold), text, new RectangleF(x, y, 160, 14), StringAlignment.Center);
            }
            string reloadHint = KeyLabel(profile.BindingFor("reload")) + (explorationSmpCombatMode ? " Reload" : " Material");
            string useHint = KeyLabel(profile.BindingFor("interact")) + " Use";
            string hint = ControllerUsable() ? "LB/RB Select   RT Fire / Mine   LT Aim / Place   Tap X Use   Hold X Reload / Repair   D-pad Up Pack" : "1-9 / Wheel Select   LMB Fire / Mine   RMB Aim / Place   "+reloadHint+"   "+useHint+"   J Maintain   I Pack";
            if (RenderWidth < 800) hint = ControllerUsable() ? "LB/RB Select  Tap X Use  Hold X Reload/Repair  D-pad Up Pack" : "1-9 Select  "+reloadHint+"  "+useHint+"  J Maintain  I Pack  P XYZ";
            DrawClippedText(g, hint, drawCache.Font(RenderWidth < 800 ? 7f : 8f, FontStyle.Bold), text, new RectangleF(12, RenderHeight - 18, RenderWidth - 24, 16), StringAlignment.Center);
        }

        private void RunSmpVoxelInteractionLiveCheck()
        {
            NativeServerResult baseline = serverClient.ExplorationSmpPosition((int)Math.Round(explorationSmpX),(int)Math.Round(explorationSmpY),(int)Math.Round(explorationSmpZ),true,"");
            if (!baseline.Ok) throw new Exception("Block event baseline failed: " + baseline.Error);
            ApplySmpBlockFeedback(baseline);
            string baselineCursor = smpBlockInbox.Cursor;
            bool found = false;
            for (int turn = 0; turn < 16 && !found; turn++)
            {
                explorationSmpYaw = turn * Math.PI / 8;
                explorationSmpPitch = -0.95;
                UpdateExplorationSmpTarget();
                int id = explorationSmpTargetBlockId;
                found = explorationSmpHasTarget && (id == 1 || id == 2 || id == 6 || id == 10 || id == 13) &&
                    Math.Abs(explorationSmpTargetWorldX - explorationSmpX) + Math.Abs(explorationSmpTargetWorldZ - explorationSmpZ) > 1.5;
            }
            if (!found) throw new Exception("No reachable starter-tool voxel found in live fixture.");
            int x = explorationSmpTargetWorldX, y = explorationSmpTargetWorldY, z = explorationSmpTargetWorldZ;
            var before = new System.Collections.Generic.Dictionary<string, int>();
            foreach (NativeSmpInventoryItem item in explorationSmpInventory.Items) before[item.ItemId] = item.Quantity;
            SelectSmpHotbar(1); fireHeld = true;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            while (SmpCollisionBlock(x, y, z) != 0 && watch.Elapsed.TotalSeconds < 12)
            {
                explorationSmpRequests.Drain();
                if (SmpCollisionBlock(x, y, z) == 0) break;
                explorationSmpEditCooldown = Math.Max(0, explorationSmpEditCooldown - 1.0 / 60);
                UpdateSmpVoxelActions(1.0 / 60, true);
                UpdateSmpBlockFeedback(1.0 / 60);
                System.Threading.Thread.Sleep(17);
            }
            fireHeld = false; CancelSmpMining();
            if (smpImpactCount < 1 || smpConfirmedBlockEffects < 1) throw new Exception("Actual held mining missed strike/break feedback");
            if (SmpCollisionBlock(x, y, z) != 0) throw new Exception("Held mining did not apply server edit: " + message);
            NativeSmpInventoryItem drop = null;
            foreach (NativeSmpInventoryItem item in explorationSmpInventory.Items)
            {
                int count; before.TryGetValue(item.ItemId, out count);
                if (item.Placeable && item.Quantity == count + 1) { drop = item; break; }
            }
            if (drop == null) throw new Exception("Completed mining did not collect exactly one resource.");
            explorationSmpInventory.SelectedItemId = drop.ItemId;
            PinSmpSelectedBuildItem();
            if (smpHotbarSlot < 2 || explorationSmpCombatMode) throw new Exception("Inventory did not pin building hotbar slot");
            explorationSmpEditCooldown = 0;
            EditExplorationSmpBlock(SmpFloorDiv(x, 16), SmpFloorDiv(y, 16), SmpFloorDiv(z, 16), SmpPositiveMod(x, 16), SmpPositiveMod(y, 16), SmpPositiveMod(z, 16), drop.PlaceBlockId, "Placed", drop.ItemId);
            watch.Restart();
            while (smpEditPending && watch.Elapsed.TotalSeconds < 8) { explorationSmpRequests.Drain(); System.Threading.Thread.Sleep(10); }
            if (SmpCollisionBlock(x, y, z) != drop.PlaceBlockId) throw new Exception("Placement did not apply: " + message);
            int oldCount; before.TryGetValue(drop.ItemId, out oldCount);
            if (explorationSmpInventory.QuantityOf(drop.ItemId) != oldCount) throw new Exception("Build did not spend exactly one resource");
            if (explorationSmpInventory.SelectedItem() != null && explorationSmpInventory.SelectedItem().ItemId != drop.ItemId)
                throw new Exception("Empty hotbar stack silently changed material");
            int effectsBeforePoll = smpConfirmedBlockEffects;
            if (effectsBeforePoll < 2) throw new Exception("Missing confirmed break/place feedback");
            NativeServerResult eventReply = serverClient.ExplorationSmpPosition((int)Math.Round(explorationSmpX),(int)Math.Round(explorationSmpY),(int)Math.Round(explorationSmpZ),true,baselineCursor);
            if (!eventReply.Ok) throw new Exception("Block event replay poll failed");
            ApplySmpBlockFeedback(eventReply);
            if (smpConfirmedBlockEffects != effectsBeforePoll) throw new Exception("Own receipt repeated its effects through the shared feed");
            smpHotbar[7] = "";
            SelectSmpHotbar(7);
            if (explorationSmpInventory.SelectedItem() != null) throw new Exception("Empty hotbar retained previous material");
            SelectSmpHotbar(0);
            Console.WriteLine("SMP C# held input -> strikes -> confirmed break/place -> shared-feed deduplication -> hotbar/spend PASS");
        }
    }
}
