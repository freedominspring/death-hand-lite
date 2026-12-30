using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    internal static class RedDotSight
    {
        internal sealed class Artwork
        {
            internal readonly string Id, AssetKey;
            internal readonly int Slot;
            internal readonly Rectangle Cell;
            internal readonly float AnchorX, AnchorY, WindowHeight;
            internal Artwork(string id, float x, float y, float height)
            {
                Id = id;
                Slot = IntegratedHip.Slot(id);
                bool armory = Slot >= 9 && Slot <= 22;
                if (armory) Cell = new Rectangle((Slot-9)%4*448,(Slot-9)/4*480,448,480);
                AssetKey = armory ? "sighted" : "redDotAds_" + id; AnchorX = x; AnchorY = y; WindowHeight = height;
            }
            internal PointF Anchor(Bitmap image) { return new PointF(image.Width * AnchorX, image.Height * AnchorY); }
            internal int DisplayWidth(Bitmap image, int width, int height, double ads = 1)
            {
                double pixels = 72 * ScaleFor(width, height) / WindowHeight;
                if (Id == "bunker_shotgun")
                {
                    // Match shotgun_raise in the Rust renderer. Keep the stock below
                    // the screen even when split-screen limits the aperture size.
                    double start = height * 0.51 / (1 - AnchorY);
                    pixels = start + Math.Max(0, pixels - start) * RaiseEase(ads * 2 - 1);
                }
                return (int)Math.Round(pixels * image.Width / image.Height);
            }
        }

        // Calibrated to the transparent aperture in each original AI sprite, not its opaque silhouette.
        internal static readonly Artwork[] Art = {
            new Artwork("bunker_ak47", 0.498803828f, 0.364035088f, 0.092503987f),
            new Artwork("bunker_pistol", 0.500398724f, 0.364832536f, 0.089314195f),
            new Artwork("bunker_pistol_pink", 0.500398724f, 0.364832536f, 0.087719298f),
            new Artwork("bunker_pistol_red", 0.500797448f, 0.364832536f, 0.087719298f),
            new Artwork("bunker_rifle", 0.498006380f, 0.347288676f, 0.092503987f),
            new Artwork("bunker_shotgun", 0.498006380f, 0.363636364f, 0.141945774f),
            new Artwork("bunker_smg", 0.499601276f, 0.364035088f, 0.087719298f),
            new Artwork("ww2_captured_kar98k", 0.498803828f, 0.355263158f, 0.089314195f),
            new Artwork("ww2_captured_mp40", 0.498006380f, 0.346889952f, 0.104465710f),
            new Artwork("ww2_lee_enfield_no4", 0.499601276f, 0.350079745f, 0.088516746f),
            new Artwork("ww2_sten_mk_ii", 0.500797448f, 0.361244019f, 0.085326954f),
            new Artwork("ww2_thompson_m1a1", 0.500000000f, 0.364433812f, 0.088516746f),
            new Artwork("ww2_webley_mk_vi", 0.498803828f, 0.360047847f, 0.076555024f)
        };
        internal static readonly string[] AssetKeys = Array.ConvertAll(Art, delegate(Artwork item) { return item.AssetKey; });
        private static readonly Dictionary<string, Artwork> byId = BuildIndex();
        private static Dictionary<string, Artwork> BuildIndex()
        {
            var index = new Dictionary<string, Artwork>(StringComparer.Ordinal);
            foreach (Artwork item in Art) index.Add(item.Id, item);
            for (int i=0; i<14; i++)
            {
                string id = IntegratedHip.IdAt(9+i);
                index.Add(id,new Artwork(id,(i%4*448+224)/2048f,(i/4*480+128)/2048f,72/2048f));
            }
            return index;
        }
        internal static Artwork ForWeapon(string id, bool pink, bool red)
        {
            if (id == "bunker_pistol") id = red ? "bunker_pistol_red" : pink ? "bunker_pistol_pink" : id;
            Artwork item;
            if (id != null && !byId.ContainsKey(id) && ArmoryFrames.For(id) != null) return byId["bunker_pistol"];
            return id != null && byId.TryGetValue(id, out item) ? item : null;
        }

        private static readonly PointF[] glow = Disc(5.5f);
        private static readonly PointF[] bloom = Disc(3.1f);
        private static readonly PointF[] dot = Disc(1.45f);

        internal static float ScaleFor(int width, int height)
        {
            return (float)Math.Max(0.25, Math.Min(height / 540.0, width / 640.0));
        }

        internal static int HipClearance(int drawY, int width, int height, double sourceTopFraction,
            double angle, double scale, double minimumY)
        {
            double top = (sourceTopFraction - 0.5) * height, bottom = height * 0.5;
            double minY = drawY + height * 0.5 + scale * (Math.Min(top * Math.Cos(angle), bottom * Math.Cos(angle)) -
                width * 0.5 * Math.Abs(Math.Sin(angle)));
            return Math.Max(0, (int)Math.Ceiling(minimumY - minY));
        }

        internal static double Visibility(bool equipped, bool owned, double ads, bool hidden, double sprint)
        {
            if (!equipped || !owned || hidden || double.IsNaN(ads) || double.IsInfinity(ads)) return 0;
            ads = Math.Max(0, Math.Min(1, ads));
            double sprintPose = Math.Max(0, Math.Min(1, sprint)) * (1 - Math.Min(1, ads * 1.5));
            if (sprintPose >= 0.22) return 0;
            return UseAdsPose(ads) ? 1 : 0;
        }

        internal static bool UseAdsPose(double ads) { return ads >= 0.5; }

        internal static double RaiseEase(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        internal static void Draw(ShooterCanvas g, PointF aim, float scale, double opacity, DrawingResourceCache cache)
        {
            if (opacity <= 0) return;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(aim.X, aim.Y);
                g.ScaleTransform(scale, scale);
                // Only the luminous aiming point is dynamic; the mounted optic is in the AI weapon sprite.
                Fill(g, glow, Color.FromArgb(30, 255, 22, 12), opacity, cache);
                Fill(g, bloom, Color.FromArgb(78, 255, 32, 20), opacity, cache);
                Fill(g, dot, Color.FromArgb(255, 255, 45, 30), opacity, cache);
            }
            finally { g.Restore(state); }
        }

        private static void Fill(ShooterCanvas g, PointF[] polygon, Color color, double opacity, DrawingResourceCache cache)
        {
            int alpha = (int)Math.Round(color.A * Math.Max(0, Math.Min(1, opacity)));
            if (alpha > 0) g.FillPolygon(cache.Brush(Color.FromArgb(alpha, color)), polygon);
        }

        private static PointF[] Disc(float radius)
        {
            var result = new PointF[12];
            for (int i = 0; i < result.Length; i++)
            {
                double angle = i * Math.PI * 2 / result.Length;
                result[i] = new PointF(radius * (float)Math.Cos(angle), radius * (float)Math.Sin(angle));
            }
            return result;
        }
    }

    internal sealed partial class GameForm
    {
        private readonly ConditionalWeakTable<Bitmap, Dictionary<Rectangle, Point>> redDotWeaponTopCache =
            new ConditionalWeakTable<Bitmap, Dictionary<Rectangle, Point>>();

        private RedDotSight.Artwork FindRedDotArtwork(Weapon weapon)
        {
            if (weapon == null || !weapon.Owned || !CombatProgressionRules.CanMountRedDot(weapon.Id) || assets == null ||
                !(deathmatchKillCamRendering ? deathmatchRenderingKiller.RedDot : weapon.RedDotEquipped)) return null;
            RedDotSight.Artwork art = RedDotSight.ForWeapon(weapon.Id, PinkPistolSkinEquipped(weapon), RedPistolSkinEquipped(weapon));
            return art != null && assets.Has(art.AssetKey) ? art : null;
        }

        private double RedDotSightAlpha(Weapon weapon)
        {
            bool hidden = thirdPerson || coopRenderingSpectator || playerHp <= 0 || reloadTimer > 0 ||
                amuletHealTimer > 0 || meleeTimer > 0 || throwTimer > 0;
            return RedDotSight.Visibility(FindRedDotArtwork(weapon) != null, weapon != null && weapon.Owned,
                adsAmount, hidden, weaponSprintPose);
        }

        private void DrawRedDotSight(ShooterCanvas g)
        {
            if (weapons == null || weaponIndex < 0 || weaponIndex >= weapons.Length) return;
            // Recoil changes the camera/shot ray, not this collimated reticle's screen-space center.
            RedDotSight.Draw(g, RedDotSightAimPoint(),
                RedDotSight.ScaleFor(RenderWidth, RenderHeight), RedDotSightAlpha(weapons[weaponIndex]), drawCache);
        }

        private PointF RedDotSightAimPoint()
        {
            // First-person DM actor mapping samples the fixed HUD center through the world transform.
            return deathmatchActive ? ThirdPersonReticleSample(RenderWidth, RenderHeight) :
                new PointF(RenderWidth / 2.0f, (float)ShotScreenCenterY());
        }

        private void AlignRedDotWeapon(Weapon weapon, Bitmap art, Rectangle source, ref PointF anchor,
            ref double screenX, ref double screenY, ref double freeT)
        {
            RedDotSight.Artwork sprite = FindRedDotArtwork(weapon);
            if (sprite == null || !object.ReferenceEquals(art, assets[sprite.AssetKey])) return;
            anchor = sprite.Anchor(art);
            PointF aim = RedDotSightAimPoint();
            screenX = aim.X;
            screenY = aim.Y;
            freeT = 0;
        }

        private static OpticMount LensMount(IntegratedHip pose)
        {
            return new OpticMount(pose.Lens.X, pose.Lens.Y, .16, 0);
        }

        private void PositionRedDotHipWeapon(IntegratedHip pose, Bitmap art, int width, int height,
            double angle, double scale, ref int drawX, ref int drawY)
        {
            if (adsAmount <= 0 || reloadTimer > 0 || amuletHealTimer > 0 || meleeTimer > 0 || throwTimer > 0) return;
            double cx = drawX + width * .5, cy = drawY + height * .5;
            RaiseIllustratedSight(pose,art,width,height,angle,scale,ref cx,ref cy);
            drawX = (int)Math.Round(cx-width*.5);
            drawY = (int)Math.Ceiling(cy-height*.5);
        }

        private void RaiseIllustratedSight(IntegratedHip pose, Bitmap art, double width, double height,
            double angle, double scale, ref double cx, ref double cy)
        {
            Rectangle source = pose.Cell;
            double x = (pose.Lens.X - .5) * width;
            double y = (pose.Lens.Y - .5) * height;
            double lensX = cx + scale * (x * Math.Cos(angle) - y * Math.Sin(angle));
            double lensY = cy + scale * (x * Math.Sin(angle) + y * Math.Cos(angle));
            double t = RedDotSight.RaiseEase(adsAmount * 2);
            PointF aim = RedDotSightAimPoint();
            // Raise one opaque pose toward the eye, then hand off to the integrated ADS art.
            // Blending two differently oriented guns produces ghost barrels and duplicate sights.
            cx += (aim.X - lensX) * t;
            cy += (aim.Y - lensY) * t;
            double bottom = (WeaponVerticalBoundsCached(art, source).Y / (double)source.Height - .5) * height;
            double bottomOffset = scale * (bottom * Math.Cos(angle) - width * .5 * Math.Abs(Math.Sin(angle)));
            cy = Math.Max(cy, RenderHeight - bottomOffset);
        }

        private int RedDotWeaponTopCached(Bitmap art, Rectangle source)
        { return WeaponVerticalBoundsCached(art, source).X; }

        private Point WeaponVerticalBoundsCached(Bitmap art, Rectangle source)
        {
            Dictionary<Rectangle, Point> tops = redDotWeaponTopCache.GetOrCreateValue(art);
            Point bounds;
            if (!tops.TryGetValue(source, out bounds))
            {
                bounds = WeaponVerticalBounds(art, source);
                tops.Add(source, bounds);
            }
            return bounds;
        }

        private void KeepReloadWeaponVisible(Bitmap art, Rectangle source, int width, int height,
            double angle, double scale, ref int drawY)
        {
            double top = (RedDotWeaponTopCached(art, source) / (double)source.Height - .5) * height;
            double topY = drawY + height * .5 + scale * (top * Math.Cos(angle) - width * .5 * Math.Abs(Math.Sin(angle)));
            double limit = RenderHeight - 190 * RedDotSight.ScaleFor(RenderWidth, RenderHeight);
            drawY -= (int)Math.Ceiling(Math.Max(0, topY - limit));
        }

        private static int RedDotWeaponTop(Bitmap art, Rectangle source)
        { return WeaponVerticalBounds(art, source).X; }

        private static Point WeaponVerticalBounds(Bitmap art, Rectangle source)
        {
            source = ClampSourceRect(art, source);
            BitmapData data = art.LockBits(source, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int[] row = new int[source.Width];
                int top = source.Height, bottom = 0;
                for (int y = 0; y < source.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x++) if ((uint)row[x] >> 24 > 20)
                    { top = Math.Min(top, y); bottom = y + 1; break; }
                }
                return new Point(Math.Min(top, bottom), bottom);
            }
            finally { art.UnlockBits(data); }
        }
    }
}
