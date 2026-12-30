using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    internal static class Beacon70
    {
        internal const string Id = "bunker_beacon70";
        internal const int UnlockLevel = 45;
        internal const int Frames = 6;
        internal const string WallArt = "beaconWallBuy";
        internal static string FrameKey(int frame) { return "beaconPose" + frame.ToString(CultureInfo.InvariantCulture); }

        internal static void Install(NativeContent content, bool withWallBuy)
        {
            int index = content.Weapons.Count;
            content.Weapons.Add(new WeaponDef {
                Id = Id, Name = "Beacon-70", Role = "assault", Sound = "rifle",
                MagSize = 70, Ammo = 70, Reserve = 140, Damage = 23, FireRate = 0.104,
                Reload = 3.35, ReloadCommit = 0.72, Spread = 0.033, AdsSpread = 0.011,
                Pellets = 1, Falloff = 0.024, MinFalloff = 0.58, ViewKick = 0.006,
                BuyCost = 3400, AmmoCost = 1250, WallLabel = "Beacon-70"
            });
            content.WeaponSprites.Add(new WeaponSpriteDef());
            content.WeaponSway.Add(new WeaponSwayDef { X=3.7, Y=2.8, Speed=0.89, Angle=0.01 });
            content.RecoilPatterns.Add(new List<RecoilPointDef> {
                new RecoilPointDef { X=0, Y=8 }, new RecoilPointDef { X=-1.6, Y=8.5 },
                new RecoilPointDef { X=1.7, Y=9 }, new RecoilPointDef { X=2.4, Y=7.5 }
            });
            const string root = "assets/beacon70/";
            for (int i=0; i<Frames; i++) content.Assets[FrameKey(i)] = root + "pose-" + i + ".png";
            content.Assets[WallArt] = root + "wall-buy.png";
            content.Assets["weaponSheet"] = root + "weapon-sheet.png";
            content.Assets["weaponAdsSheet"] = root + "weapon-ads-sheet.png";
            content.Assets["wallBuySheet"] = root + "wall-buy-sheet.png";
            if (!withWallBuy) return;
            if (content.BaseMap[76,44] == 0 || content.BaseMap[76,43] != 0)
                throw new InvalidOperationException("Beacon-70 wall buy requires an open north approach in Cryo Storage.");
            content.WallBuys.Add(new WallBuyDef { X=76.5, Y=43.48, CellX=76, CellY=44,
                Side=0, Face="north", OffsetMin=0.05, OffsetMax=0.95, Top=0.24, Bottom=0.66, Weapon=index });
        }

        internal static void CheckLegacySheet(Bitmap baseArt, Bitmap expanded)
        {
            if (baseArt == null || expanded == null || expanded.Width != baseArt.Width * 6 / 5 || expanded.Height != baseArt.Height)
                throw new InvalidOperationException("Beacon atlas did not preserve the legacy row and column dimensions.");
            for(int y=3;y<baseArt.Height;y+=13)for(int x=2;x<baseArt.Width;x+=11)
                if(baseArt.GetPixel(x,y).ToArgb()!=expanded.GetPixel(x,y).ToArgb())
                    throw new InvalidOperationException("Beacon atlas altered legacy weapon art.");
        }

        internal static int Frame(bool ads, double recoil, double reload)
        {
            if (reload >= 0.0) return reload < .19 || reload >= .86 ? 0 : reload < .50 ? 4 : 5;
            return (ads ? 2 : 0) + (recoil > .49 ? 1 : 0);
        }

        internal static readonly PointF[] Monitor = {
            new PointF(322,279), new PointF(306,257), new PointF(245,288),
            new PointF(245,262), new PointF(354,204), new PointF(320,204)
        };
        private static readonly byte[] Segments = { 63, 6, 91, 79, 102, 109, 125, 7, 127, 111 };
        private static readonly RectangleF[] SegmentRects = {
            new RectangleF(2,0,8,2), new RectangleF(10,2,2,7), new RectangleF(10,11,2,7),
            new RectangleF(2,18,8,2), new RectangleF(0,11,2,7), new RectangleF(0,2,2,7), new RectangleF(2,9,8,2)
        };

        internal static void DrawMonitor(ShooterCanvas g, int frame, int magazine)
        {
            magazine = Math.Max(0, Math.Min(70, magazine));
            PointF p = Monitor[frame];
            using (var panel = new SolidBrush(Color.FromArgb(235,18,30,26)))
            using (var light = new SolidBrush(magazine < 11 ? Color.FromArgb(255,167,77) : Color.FromArgb(180,255,212)))
            {
                g.FillRectangle(panel, p.X-17, p.Y-12, 34, 24);
                for (int i=0; i<2; i++)
                {
                    int bits = Segments[i == 0 ? magazine/10 : magazine%10];
                    for (int s=0; s<7; s++)
                    {
                        if ((bits & (1<<s)) == 0) continue;
                        RectangleF r = SegmentRects[s];
                        g.FillRectangle(light, p.X-13 + i*14+r.X, p.Y-10+r.Y, r.Width, r.Height);
                    }
                }
            }
        }
    }

    internal partial class GameForm
    {
        private bool DrawBeacon70(ShooterCanvas g, Weapon weapon)
        {
            if (weapon.Id != Beacon70.Id) return false;
            double sprintPose = Math.Max(0,Math.Min(1,weaponSprintPose))*(1-adsAmount);
            bool reload = reloadTimer > 0 && reloadWeaponIndex == weaponIndex;
            double progress = reload ? 1 - reloadTimer/Math.Max(.01,reloadDuration) : -1;
            int frame = Beacon70.Frame(adsAmount > .53 && sprintPose < .25, weapon.Recoil, progress);
            Bitmap bitmap = assets[Beacon70.FrameKey(frame)];
            if (bitmap == null) return false;
            bool sight = frame == 2 || frame == 3;
            float scale = RenderHeight / (sight ? 551f : 500f);
            float anchorX = sight ? (frame == 2 ? 258 : 257) : 159;
            float anchorY = sight ? (frame == 2 ? 152 : 133) : 179;
            float kick = (float)(weapon.Recoil*weapon.Recoil);
            float lift = sight ? 0 : (float)(Math.Sin(playerBob)*(2 + Math.Min(1,Math.Abs(playerVelX)+Math.Abs(playerVelY))*6) + 60*sprintPose);
            if(!reload && roundTraces.Count!=0){
                PointF uv=HipBarrel(weapon.Id,frame==1);
                double x=sight?anchorX:512*uv.X,y=sight?anchorY+12:512*uv.Y;
                DrawRoundTraces(g,weapon,PosePoint(RenderWidth/2f+(sight?0:17)*scale,RenderHeight/2f+scale*(kick*12+lift),
                    x-anchorX,y-anchorY,sight?0:kick*1.4*Math.PI/180,scale));
            }
            var transform = g.Save();
            try
            {
                float insert=reload?(float)ReloadInbetween(progress):0;
                g.TranslateTransform(RenderWidth/2f + ((sight ? 0 : 17)+insert)*scale,
                    RenderHeight/2f + scale*(kick*12+lift+(reload ? 22*(float)Math.Sin(progress*Math.PI) : 0)));
                if (!sight) g.RotateTransform(kick * 1.4f+insert*.14f);
                g.ScaleTransform(scale,scale);
                g.TranslateTransform(-anchorX,-anchorY);
                g.DrawImage(bitmap,new RectangleF(0,0,512,512));
                Beacon70.DrawMonitor(g,frame,weapon.Ammo);
            }
            finally { g.Restore(transform); }
            return true;
        }
    }
}
