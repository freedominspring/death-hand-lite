using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private bool smpShowCoordinates = true;
        private bool SmpQuickMeleeActive { get { return explorationSmpHeldActionTimer > 0 && explorationSmpHeldActionKind == "knife"; } }

        private static string SmpCoordinateLabel(double x, double y, double z)
        {
            return "XYZ " + Math.Floor(x).ToString(CultureInfo.InvariantCulture) + ", " +
                Math.Floor(y).ToString(CultureInfo.InvariantCulture) + ", " + Math.Floor(z).ToString(CultureInfo.InvariantCulture);
        }

        private void QuickSmpMelee()
        {
            if (explorationSmpCodexOpen || fullMapOpen || explorationSmpWorldMapOpen || IsExplorationSmpDialogueVisible() || SmpQuickMeleeActive) return;
            SubmitSmpWeapon("melee");
        }

        private bool DrawSmpQuickMelee(Graphics g)
        {
            if (!SmpQuickMeleeActive) return false;
            // The existing AI knife sheet replaces the gun for the complete swing.
            if (!assets.Has("knifeMeleeSheet")) return true;
            Bitmap sheet = assets["knifeMeleeSheet"];
            double phase = Clamp(1.0 - explorationSmpHeldActionTimer / explorationSmpHeldActionDuration, 0, 1);
            int frame = phase < 0.2 ? 0 : phase < 0.45 ? 1 : phase < 0.72 ? 2 : 3;
            float width = Math.Min(RenderWidth * 0.75f, Math.Max(280f, RenderWidth * 0.48f));
            float height = width * sheet.Height / (sheet.Width / 4f);
            float lunge = (float)Math.Sin(phase * Math.PI);
            RectangleF destination = new RectangleF(RenderWidth * 0.5f - width * 0.5f + 28 - 48 * lunge,
                RenderHeight - height - 26 + 52 * (1 - lunge), width, height);
            assets.DrawFrame(g, "knifeMeleeSheet", frame, 4, 1, destination, 1f);
            return true;
        }

        private void RunSmpSessionControlChecks()
        {
            bool coordinates = smpShowCoordinates;
            bool wasPaused = paused;
            keys.Remove(Keys.P);
            OnKeyDown(this, new KeyEventArgs(Keys.P));
            if (smpShowCoordinates == coordinates || paused != wasPaused) throw new Exception("SMP P did not toggle coordinates without pausing.");
            OnKeyDown(this, new KeyEventArgs(Keys.P));
            if (smpShowCoordinates == coordinates) throw new Exception("SMP coordinate toggle repeated on held key.");
            OnKeyUp(this, new KeyEventArgs(Keys.P));
            OnKeyDown(this, new KeyEventArgs(Keys.P));
            OnKeyUp(this, new KeyEventArgs(Keys.P));
            if (smpShowCoordinates != coordinates || SmpCoordinateLabel(-0.1, 34.9, -16.1) != "XYZ -1, 34, -17")
                throw new Exception("SMP negative-coordinate/readout mismatch.");
            RunSmpKeyboardOverlayChecks();
            RunSmpActorDrawChecks();
            if (!assets.Has("knifeMeleeSheet")) throw new Exception("SMP knife AI sprite missing from portable install.");
            int w = 640, h = 360;
            int oldWidth = activeRenderWidth, oldHeight = activeRenderHeight;
            string oldKind = explorationSmpHeldActionKind;
            double oldTimer = explorationSmpHeldActionTimer, oldDuration = explorationSmpHeldActionDuration;
            try {
                activeRenderWidth = w; activeRenderHeight = h;
                TriggerExplorationSmpHeldAction("knife", 0.6); explorationSmpHeldActionTimer = 0.3;
                using (var expected = new Bitmap(w, h)) using (var actual = new Bitmap(w, h)) {
                    using (Graphics g = Graphics.FromImage(expected)) DrawSmpQuickMelee(g);
                    using (Graphics g = Graphics.FromImage(actual)) DrawExplorationSmpHeldItem(g);
                    bool visible = false;
                    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
                        Color pixel = actual.GetPixel(x, y); visible |= pixel.A > 0;
                        if (pixel.ToArgb() != expected.GetPixel(x, y).ToArgb()) throw new Exception("SMP gun remained visible during knife swing.");
                    }
                    if (!visible) throw new Exception("SMP knife animation is invisible.");
                }
            } finally {
                activeRenderWidth = oldWidth; activeRenderHeight = oldHeight;
                explorationSmpHeldActionKind = oldKind; explorationSmpHeldActionTimer = oldTimer; explorationSmpHeldActionDuration = oldDuration;
            }
            Console.WriteLine("SMP actual input: P edge toggle, negative coordinates, AI knife visible with gun hidden PASS.");
        }

        private void RunSmpKeyboardOverlayChecks()
        {
            int slot = smpHotbarSlot;
            bool localMap = fullMapOpen, worldMap = explorationSmpWorldMapOpen;
            NativeSmpDialogue dialogue = explorationSmpDialogue;
            double dialogueTimer = explorationSmpDialogueTimer;
            bool codex = explorationSmpCodexOpen;
            double hp = playerHp;
            try
            {
                playerHp = 100;
                fullMapOpen = explorationSmpWorldMapOpen = explorationSmpCodexOpen = false;
                explorationSmpDialogue = null; explorationSmpDialogueTimer = 0;
                keys.Remove(Keys.I);
                OnKeyDown(this, new KeyEventArgs(Keys.I));
                OnKeyDown(this, new KeyEventArgs(Keys.I));
                OnKeyUp(this, new KeyEventArgs(Keys.I));
                if (!explorationSmpCodexOpen) throw new Exception("Holding I repeatedly toggled the SMP inventory.");
                CloseExplorationSmpCodex();
                foreach (string context in new[] { "local map", "world map", "dialogue" })
                {
                    SelectSmpHotbar(1);
                    fullMapOpen = context == "local map";
                    explorationSmpWorldMapOpen = context == "world map";
                    explorationSmpDialogue = context == "dialogue" ? new NativeSmpDialogue() : null;
                    explorationSmpDialogueTimer = context == "dialogue" ? 9 : 0;
                    OnKeyDown(this, new KeyEventArgs(Keys.D1));
                    OnKeyUp(this, new KeyEventArgs(Keys.D1));
                    if (smpHotbarSlot != 1 || explorationSmpCombatMode)
                        throw new Exception("SMP " + context + " allowed gameplay hotbar input behind its overlay.");
                }
            }
            finally
            {
                fullMapOpen = localMap; explorationSmpWorldMapOpen = worldMap;
                explorationSmpDialogue = dialogue; explorationSmpDialogueTimer = dialogueTimer;
                explorationSmpCodexOpen = codex;
                playerHp = hp;
                SelectSmpHotbar(slot);
            }
            Console.WriteLine("SMP actual keyboard: inventory toggle edge and maps/NPC dialogue consume gameplay actions PASS.");
        }

        private void RunSmpActorDrawChecks()
        {
            var entities = explorationSmpEntities;
            double x = explorationSmpX, y = explorationSmpY, z = explorationSmpZ;
            double yaw = explorationSmpYaw, pitch = explorationSmpPitch;
            int width = activeRenderWidth, height = activeRenderHeight;
            try
            {
                activeRenderWidth = 320; activeRenderHeight = 180;
                explorationSmpX = explorationSmpZ = .5; explorationSmpY = 2;
                explorationSmpYaw = 0; explorationSmpPitch = .7;
                SmpCamera camera = CurrentSmpCamera();
                var wall = SmpRenderingAuditTests.Face(camera, new[] { .8, -10.0, -10, .8, 10, -10, .8, 10, 10, .8, -10, 10 }, 0, .8);
                foreach (string kind in new[] { "npc", "player", "enemy" })
                foreach (bool blocked in new[] { false, true })
                {
                    explorationSmpEntities = new System.Collections.Generic.List<NativeSmpEntity> {
                        new NativeSmpEntity { Id = "projection-check", Kind = kind, ExactX = 1.1,
                            ExactY = kind == "player" ? 2 : 1, ExactZ = .5, Hp = 100, MaxHp = 100 }
                    };
                    var faces = new System.Collections.Generic.List<SmpVoxelFaceProjection>();
                    if (blocked) faces.Add(wall);
                    smpWorldDepth.Begin(faces, camera, new float[320 * 180]);
                    using (var bitmap = new Bitmap(320, 180))
                    {
                        using (Graphics g = Graphics.FromImage(bitmap)) DrawExplorationSmpWorldEntities(g, new Rectangle(0, 0, 320, 180), 90);
                        int visiblePixels = 0;
                        for (int py = 0; py < 180; py++) for (int px = 0; px < 320; px++)
                            if (bitmap.GetPixel(px, py).A > 0) visiblePixels++;
                        if (blocked ? visiblePixels != 0 : visiblePixels < 30)
                            throw new Exception("SMP actual actor draw lost a pitched head or leaked through cover: " + kind + "/" + blocked);
                    }
                }
            }
            finally
            {
                explorationSmpEntities = entities;
                explorationSmpX = x; explorationSmpY = y; explorationSmpZ = z;
                explorationSmpYaw = yaw; explorationSmpPitch = pitch;
                activeRenderWidth = width; activeRenderHeight = height;
                smpWorldDepth.Begin(new System.Collections.Generic.List<SmpVoxelFaceProjection>(), CurrentSmpCamera(), new float[RenderWidth * RenderHeight]);
            }
            Console.WriteLine("SMP actual actor draw: pitched NPC/player/enemy heads remain visible; foreground walls block every pixel PASS.");
        }
    }
}
