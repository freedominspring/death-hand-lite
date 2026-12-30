using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal static class SmpHeldWeaponLayout
    {
        internal static PointF Muzzle(string weapon)
        {
            // Anchors belong to the authored ready-frame canvas, not its transparent bounds.
            // Retaining that canvas keeps firing/reload hand motion from being recentered.
            switch (weapon) {
                case "weapon_pistol": return new PointF(.40f, .52f);
                case "weapon_shotgun": return new PointF(.36f, .30f);
                case "weapon_smg": return new PointF(.34f, .44f);
                case "weapon_rifle": return new PointF(.24f, .31f);
                case "weapon_ak47": return new PointF(.12f, .18f);
                case "weapon_plasma_rifle": return new PointF(.30f, .30f);
                case "weapon_frontier_battle_rifle": return new PointF(.22f, .31f);
                default: return new PointF(.5f, .5f);
            }
        }

        internal static PointF ProjectMuzzle(string weapon, RectangleF destination)
        {
            PointF anchor = Muzzle(weapon);
            return new PointF(destination.X + anchor.X * destination.Width, destination.Y + anchor.Y * destination.Height);
        }

        internal static RectangleF Hip(string weapon, Size source, int width, int height, float poseScale)
        {
            if (source.Width <= 0 || source.Height <= 0 || width <= 0 || height <= 0) return RectangleF.Empty;
            float ratio = source.Width / (float)source.Height;
            float pose = Math.Max(.85f, Math.Min(1.05f, poseScale));
            if (weapon == "weapon_sword" || weapon == "weapon_energy_sword") {
                float swordHeight = Math.Min(height * .63f, width * .46f / ratio) * pose;
                float swordWidth = swordHeight * ratio;
                return new RectangleF(width * .60f - swordWidth * .5f, height - swordHeight + height * .015f, swordWidth, swordHeight);
            }
            PointF anchor = Muzzle(weapon);
            bool pistol = weapon == "weapon_pistol";
            float muzzleX = width * .5f + (pistol ? 0 : height * .02f);
            float muzzleY = height * .55f;
            float preferredHeight = height * (pistol ? .82f : weapon == "weapon_frontier_battle_rifle" ? 1.12f : .96f) * pose;
            float h = Math.Max(preferredHeight, (height + height * .025f - muzzleY) / (1 - anchor.Y));
            // Only the AK receiver is cut along the side of its source cell.
            // Extend that edge off-screen without moving its muzzle away from aim.
            if (weapon == "weapon_ak47")
                h = Math.Max(h, (width + 2 - muzzleX) / ((1 - anchor.X) * ratio) * Math.Max(1, pose));
            float w = h * ratio;
            return new RectangleF(muzzleX - anchor.X * w, muzzleY - anchor.Y * h, w, h);
        }

        internal static RectangleF Reload(string weapon, Size source, int width, int height)
        {
            if (source.Width <= 0 || source.Height <= 0 || width <= 0 || height <= 0) return RectangleF.Empty;
            float ratio = source.Width / (float)source.Height;
            float h = Math.Min(height * .56f, width * .58f / ratio);
            float w = h * ratio;
            float x = weapon == "weapon_ak47" ? width - w + 2 : width * .62f - w * .5f;
            return new RectangleF(x, height - h + height * .015f, w, h);
        }

        internal static void SelfTest()
        {
            foreach (Size source in new[] { new Size(313, 418), new Size(624, 416), new Size(512, 512) })
            foreach (Size view in new[] { new Size(640, 360), new Size(960, 540), new Size(1280, 1024), new Size(2560, 1080) })
            foreach (float pose in new[] { .9f, 1f, 1.04f })
            foreach (string weapon in new[] { "weapon_pistol", "weapon_shotgun", "weapon_smg", "weapon_rifle", "weapon_ak47",
                "weapon_plasma_rifle", "weapon_frontier_battle_rifle", "weapon_sword", "weapon_energy_sword" })
            {
                RectangleF dest = Hip(weapon, source, view.Width, view.Height, pose);
                PointF muzzle = ProjectMuzzle(weapon, dest);
                bool sword = weapon.Contains("sword");
                if (Math.Abs(dest.Width / dest.Height - source.Width / (float)source.Height) > .0001f ||
                    dest.Bottom < view.Height || dest.Top >= view.Height || dest.Right <= 0 || dest.Left >= view.Width ||
                    (!sword && (Math.Abs(muzzle.X - view.Width * .5f) > view.Height * .021f || Math.Abs(muzzle.Y - view.Height * .55f) > .001f)) ||
                    (weapon == "weapon_ak47" && dest.Right < view.Width))
                    throw new InvalidOperationException("SMP held weapon lost its authored proportions, aim anchor or lower attachment: " + weapon);
            }
            Console.WriteLine("SMP held weapons: per-weapon muzzle near shot center, authored aspect, attached hands and AK side edge at four viewport shapes PASS");
        }
    }
}
