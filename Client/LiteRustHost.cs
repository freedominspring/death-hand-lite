using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly bool liteRustHosted;
        private bool liteHostExit, liteHostFocused = true;
        private Bitmap liteHostPixels;
        private LiteHostedShooter liteHostShooter;
        private NativeAssets zombieFallbackAssetOwner;
        private int liteHostFrameCount;
        private static NativeGamepadState[] liteHostPads;

        internal static bool RustPadSnapshot(int slot, out NativeGamepadState state)
        {
            state = liteHostPads != null ? liteHostPads[slot] : new NativeGamepadState { Slot = slot };
            return liteHostPads != null;
        }

        private void ApplyLiteMouseDelta(double dx, double dy)
        {
            if (Math.Abs(dx) > MouseLookDiscardDelta || Math.Abs(dy) > MouseLookDiscardDelta) return;
            double mouseSpeed = Math.Sqrt(dx * dx + dy * dy);
            double accel = 1.0 + profile.MouseAcceleration * Clamp(mouseSpeed / 24.0, 0.0, 2.4);
            double sensitivity = profile.Sensitivity * (1.0 - (IsExplorationSmp() ? smpAds : adsAmount) * 0.38);
            double yawStep = Clamp(dx * 0.0042 * accel * sensitivity, -MouseLookMaxYawStep, MouseLookMaxYawStep);
            double pitchStep = Clamp(dy * 0.84 * accel * sensitivity, -MouseLookMaxPitchStep, MouseLookMaxPitchStep);
            if (IsExplorationSmp()) ApplySmpLook(yawStep, -pitchStep * 0.005);
            else
            {
                playerAngle += yawStep;
                pitch = Clamp(pitch - pitchStep, -RenderHeight * 0.25, RenderHeight * 0.25);
            }
        }

        internal static int RunRustHostedEngine(string[] args)
        {
            if (args.Length != 1 && (args.Length != 2 || Directory.Exists(args[1]) || File.Exists(args[1])))
                return 2;
            if (args.Length == 2) Profile.TestDataDirectory = Path.GetFullPath(args[1]);
            liteHostPads = new NativeGamepadState[4];
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            CrashReporter.Run(delegate {
                using (var engine = new GameForm(false, rustHosted: true))
                {
                    // The hidden handle dispatches engine callbacks but never presents gameplay.
                    if (engine.Handle == IntPtr.Zero) throw new InvalidOperationException("Could not create the engine callback handle.");
                    engine.FormClosed += delegate { engine.liteHostExit = true; };
                    engine.ClientSize = new Size(BaseRenderWidth, BaseRenderHeight + GameBrandingFooterHeight);
                    engine.CalculateGameRect();
                    try { engine.RunRustFrameStream(Console.OpenStandardInput(), Console.OpenStandardOutput(), args.Length == 2); }
                    finally
                    {
                        if (!engine.IsDisposed)
                        {
                            engine.AbandonServerRun();
                            engine.Close();
                        }
                    }
                }
            }, "lite", NativeServerClient.ProtocolVersion, Profile.TestDataDirectory, false);
            return Environment.ExitCode;
        }

        private void RunRustFrameStream(Stream input, Stream output, bool fixture)
        {
            using (var shooter = new LiteHostedShooter())
            using (var pixels = new Bitmap(BaseRenderWidth, BaseRenderHeight + GameBrandingFooterHeight, PixelFormat.Format32bppPArgb))
            using (var reader = new BinaryReader(input))
            using (var writer = new BinaryWriter(output))
            {
                var bytes = new byte[pixels.Width * pixels.Height * 4];
                liteHostShooter = shooter;
                liteHostPixels = fixture ? pixels : null;
                clock.Restart();
                // Input may close the form between frames. Acknowledge on the next frame request.
                while (true)
                {
                    int command;
                    try { command = reader.ReadInt32(); } catch (EndOfStreamException) { break; }
                    int a = reader.ReadInt32(), b = reader.ReadInt32(), c = reader.ReadInt32();
                    if (command == 0) break;
                    if (command == 1)
                    {
                        if (!liteHostExit) Application.DoEvents();
                        if (!liteHostExit) OnTick(null, EventArgs.Empty);
                        if (liteHostExit)
                        {
                            writer.Write(0x31454844); // DHE1, not a truncated pixel frame.
                            writer.Write(new byte[28]);
                            writer.Flush();
                            break;
                        }
                        bool menu = IsMenuVisible();
                        if (!menu && shooterDirectFrame != null && shooterDirectFrame.Ready)
                        {
                            if (!shooter.TryDraw(shooterDirectFrame, frame))
                                shooterDirectFrame.EnsureCpuFrame();
                        }
                        using (Graphics g = Graphics.FromImage(pixels))
                        {
                            g.DrawImageUnscaled(frame, 0, 0);
                            if (menu) DrawHighResolutionMenu(g);
                            if (liteHostFrameCount++ == 0) DrawGameBrandingFooter(g);
                        }
                        var locked = pixels.LockBits(new Rectangle(0, 0, pixels.Width, pixels.Height),
                            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                        try
                        {
                            if (locked.Stride == pixels.Width * 4) Marshal.Copy(locked.Scan0, bytes, 0, bytes.Length);
                            else
                                for (int y = 0; y < pixels.Height; y++)
                                    Marshal.Copy(IntPtr.Add(locked.Scan0, y * locked.Stride), bytes, y * pixels.Width * 4, pixels.Width * 4);
                        }
                        finally { pixels.UnlockBits(locked); }
                        writer.Write(0x31464844); // DHF1
                        writer.Write(pixels.Width);
                        writer.Write(pixels.Height);
                        writer.Write(bytes.Length);
                        int flags = (mouseActive && liteHostFocused && !IsMenuVisible() ? 1 : 0) |
                            (profile.VSync ? 2 : 0) | (profile.DisplayMode == "fullscreen" ? 4 : 0) |
                            (profile.DisplayMode == "borderless" ? 8 : 0) | (menu ? 16 : 0) |
                            (profile.TextureFiltering == DeadSignalRendererSettings.FilterLinear ? 32 : 0);
                        writer.Write(flags);
                        writer.Write((int)Math.Round(FrameTargetSeconds(running && !paused && !gameOver, IsMenuVisible()) * 1000000));
                        Size resolution = Profile.DisplayResolutionSize(profile.DisplayResolution);
                        writer.Write(resolution.Width); writer.Write(resolution.Height);
                        writer.Write(bytes);
                        writer.Flush();
                        continue;
                    }
                    if (liteHostExit) continue;
                    if (command == 90 && fixture) { RunRustFixture(a, b, writer); continue; }
                    if (command >= 10 && command <= 13)
                    {
                        int slot = command - 10;
                        liteHostPads[slot] = new NativeGamepadState {
                            Slot = slot, Connected = ((uint)a & 0x80000000U) != 0, Buttons = (ushort)a,
                            LeftTrigger = ((a >> 16) & 255) / 255.0, RightTrigger = ((a >> 24) & 127) / 127.0,
                            LeftX = RustThumb((short)b), LeftY = RustThumb((short)(b >> 16)),
                            RightX = RustThumb((short)c), RightY = RustThumb((short)(c >> 16))
                        };
                        continue;
                    }
                    if (command == 7)
                    {
                        liteHostFocused = a != 0;
                        if (!liteHostFocused)
                        {
                            keys.Clear(); fireHeld = false; adsHeld = false;
                            CancelMapScoreboardHold();
                            FinishWallBuyUpgradeHold(true);
                            if (running && !paused) TogglePauseFromInput();
                        }
                        continue;
                    }
                    if (!liteHostFocused) continue;
                    switch (command)
                    {
                        case 2:
                            if (a > 0 && a <= 255)
                            {
                                Keys modifiers = (c & 1) != 0 ? Keys.Shift : Keys.None;
                                if ((c & 2) != 0) modifiers |= Keys.Control;
                                if ((c & 4) != 0) modifiers |= Keys.Alt;
                                var args = new KeyEventArgs((Keys)a | modifiers);
                                if (b == 0) OnKeyUp(null, args); else OnKeyDown(null, args);
                            }
                            break;
                        case 3: OnMouseMove(null, new MouseEventArgs(MouseButtons.None, 0, a, b, 0)); break;
                        case 4:
                            MouseButtons button = c == 1 || c == -1 ? MouseButtons.Left :
                                c == 2 || c == -2 ? MouseButtons.Right : MouseButtons.Middle;
                            var click = new MouseEventArgs(button, 1, a, b, 0);
                            if (c > 0) OnMouseDown(null, click); else OnMouseUp(null, click);
                            break;
                        case 5: OnMouseWheel(null, new MouseEventArgs(MouseButtons.None, 0, a, b, c)); break;
                        case 6:
                            if (mouseActive && !LiteControllerOnly && !IsMenuVisible() && textEntryMode == TextEntryMode.None)
                                ApplyLiteMouseDelta(a / 100.0, b / 100.0);
                            break;
                        default: throw new InvalidDataException("Unknown Rust shell command.");
                    }
                }
            }
        }

        private static double RustThumb(short value) { return value < 0 ? value / 32768.0 : value / 32767.0; }

        private void RunRustFixture(int action, int map, BinaryWriter output)
        {
            if (action == 1 || action == 2)
            {
                if (!profileActivationReady)
                {
                    CreateLocalProfile("Rust Shell Fixture");
                    CompleteProfileActivationMenu();
                }
                if (action == 1) {
                    selectedMapIndex = Math.Max(0, Math.Min(1,map));
                    pendingGameMode = HordeGameMode;
                    profile.SelectedMapId = CurrentMap().Id;
                    StartNewNativeRun();
                }
                else { arenaMapIndex=Math.Max(0,Math.Min(mapOptions.Length-1,map)); StartDeathmatch("bots"); }
            }
            else if (action == 3) ReturnToMainMenuFromRun();
            else if (action == 4) EndRun();
            else if (action == 5 || action == 8)
            {
                if (!profileActivationReady) throw new InvalidOperationException("Start a fixture profile before split testing.");
                if (splitSecondProfile == null) CreateSplitSecondProfile("Rust Shell Guest");
                if(action==8) arenaMapIndex=Math.Max(0,Math.Min(mapOptions.Length-1,map));
                pendingGameMode = map == 0 && action == 5 ? HordeGameMode : DeathmatchGameMode;
                deathmatchMode = "splitscreen";
                liteCompetitiveHorde = map == 0 && action == 5;
                if (!EnableSplitScreenFromMenu(false)) throw new InvalidOperationException(menuStatus);
                StartNewNativeRun();
            }
            else if (action == 6 && liteHostPixels != null && map >= 0 && map <= 9)
                liteHostPixels.Save(Path.Combine(Profile.TestDataDirectory, "frame-" + map + ".png"), ImageFormat.Png);
            else if (action == 7 && running)
            {
                RoomDef room = null;
                foreach (RoomDef candidate in content.Rooms)
                {
                    if (candidate.Exterior == (map == 1) && (room == null || candidate.W * candidate.H > room.W * room.H))
                        room = candidate;
                }
                if (room == null) throw new InvalidOperationException("No requested performance-test room.");
                playerX = room.X + room.W * .5;
                playerY = room.Y + room.H * .5;
                playerAngle = 0;
                if (splitScreenActive)
                {
                    splitSecondPlayer.X = playerX - 1;
                    splitSecondPlayer.Y = playerY;
                    splitSecondPlayer.Angle = .7;
                }
            }
            else if (action == 9 && running && deathmatchActive)
            {
                int rifle=Array.FindIndex(weapons,w=>w.Id==Beacon70.Id);
                if(rifle<0)throw new InvalidOperationException("Fixture cannot find Beacon-70.");
                weaponIndex=rifle;
                weapons[rifle].Owned=true;
                weapons[rifle].Ammo=Math.Max(0,Math.Min(70,map));
            }
            else if (action != 0) throw new InvalidDataException("Unknown test action.");
            output.Write(0x31544844); // DHT1
            output.Write(running ? 1 : 0);
            output.Write(deathmatchActive ? 1 : 0);
            output.Write(MapIndexForId(content.MapId));
            output.Write(weapons == null ? -1 : weapons[weaponIndex].Ammo);
            output.Write(BitConverter.DoubleToInt64Bits(playerAngle));
            bool historicallyCorrect = weapons != null && weaponIndex >= 0 && weaponIndex < weapons.Length &&
                weapons[weaponIndex].Id.StartsWith("ww2_", StringComparison.Ordinal);
            output.Write((menuPage == NativeMenuPage.LiteResults ? 1 : 0) | (splitScreenActive ? 2 : 0) |
                (paused ? 4 : 0) | (historicallyCorrect ? 8 : 0) |
                (liteHostShooter != null && liteHostShooter.DrewFrame ? 16 : 0));
            output.Flush();
        }
    }
}
