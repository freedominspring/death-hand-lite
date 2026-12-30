using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private struct OpticMount
        {
            internal double X, Y, Width, Angle;
            internal int View;
            internal OpticMount(double x, double y, double width, int view, double angle = 0)
            { X = x; Y = y; Width = width; View = view; Angle = angle; }
        }

        private Bitmap opticHardware;
        private Bitmap illuminatedOptic;
        private readonly Rectangle[] opticHardwareSources = new Rectangle[6];
        // Normalized on the original AI art, including the transparent margin. Original
        // rows: hip, fire, four reload cells. Armory: hip/fire and the two reload cells.
        // Keep the anchor inside the painted top surface; snapping up to the first alpha
        // pixel can follow a flash, hand or a projecting detail on the wrong plane.
        private static readonly Dictionary<string, OpticMount[]> hipOpticMounts = new Dictionary<string, OpticMount[]> {
            { "bunker_pistol", new[] {
                new OpticMount(.4067,.5645,.1508,0,0), new OpticMount(.4354,.5538,.1508,0,0), new OpticMount(.4713,.3495,.1508,5,35),
                new OpticMount(.5144,.4409,.1508,5,19), new OpticMount(.4928,.3763,.1508,5,32), new OpticMount(.2487,.6237,.1508,0,0) } },
            { "bunker_shotgun", new[] {
                new OpticMount(.579,.6882,.201,0,-6), new OpticMount(.579,.6989,.201,0,-6), new OpticMount(.6149,.6935,.1939,0,-9),
                new OpticMount(.7154,.7849,.1939,0,-10), new OpticMount(.6292,.7097,.1939,0,-9), new OpticMount(.4641,.7419,.1939,0,-7) } },
            { "bunker_smg", new[] {
                new OpticMount(.5072,.5269,.1723,5,4), new OpticMount(.4856,.5161,.1723,5,4), new OpticMount(.421,.4677,.1723,5,10),
                new OpticMount(.4928,.5484,.1723,5,0), new OpticMount(.4497,.5,.1723,5,8), new OpticMount(.3779,.5968,.1723,5,2) } },
            { "bunker_rifle", new[] {
                new OpticMount(.579,.5591,.1867,5,8), new OpticMount(.5646,.6022,.1867,5,7), new OpticMount(.4856,.5323,.1867,5,22),
                new OpticMount(.6723,.6398,.1867,5,13), new OpticMount(.5359,.5538,.1867,5,19), new OpticMount(.4713,.6129,.1867,5,8) } },
            { "bunker_ak47", new[] {
                new OpticMount(.6795,.3656,.2082,5,3), new OpticMount(.6795,.4032,.2082,5,3), new OpticMount(.6508,.6559,.2082,5,4),
                new OpticMount(.7441,.6935,.2082,5,-7), new OpticMount(.6651,.672,.2082,5,3), new OpticMount(.5646,.4301,.2082,5,1) } },
            { "ww2_webley_mk_vi", new[] {
                new OpticMount(.2487,.4946,.1364,5,-3), new OpticMount(.2559,.4946,.1364,5,-3), new OpticMount(.22,.5484,.1364,5,-8),
                new OpticMount(.3277,.5054,.1364,5,3), new OpticMount(.2487,.5269,.1364,5,0), new OpticMount(.2559,.5,.1364,5,-3) } },
            { "ww2_sten_mk_ii", new[] {
                new OpticMount(.6939,.6129,.1508,5,6), new OpticMount(.7154,.5968,.1508,5,6), new OpticMount(.6364,.6882,.1508,5,-1),
                new OpticMount(.7298,.5968,.1508,5,9), new OpticMount(.6651,.6505,.1508,5,0), new OpticMount(.6867,.629,.1508,5,7) } },
            { "ww2_captured_mp40", new[] {
                new OpticMount(.6149,.5645,.1436,5,4), new OpticMount(.6364,.5645,.1436,5,4), new OpticMount(.5359,.6505,.1436,5,-4),
                new OpticMount(.658,.5538,.1436,5,12), new OpticMount(.5718,.6022,.1436,5,-1), new OpticMount(.6005,.5699,.1436,5,4) } },
            { "ww2_thompson_m1a1", new[] {
                new OpticMount(.605,.4075,.135,5,1), new OpticMount(.64,.49,.135,5,1), new OpticMount(.67,.535,.14,5,-5),
                new OpticMount(.69,.535,.14,5,-5), new OpticMount(.72,.535,.14,5,-5), new OpticMount(.685,.535,.14,5,-5) } },
            { "dm_m9", new[] {
                new OpticMount(.4606,.4278,.169,5,7), new OpticMount(.6263,.3422,.1526,5,10), new OpticMount(.7476,.3155,.1561,5,21) } },
            { "dm_mp5", new[] {
                new OpticMount(.4795,.4385,.1844,5,7), new OpticMount(.5756,.3743,.1764,5,10), new OpticMount(.7411,.3422,.1758,5,16) } },
            { "dm_m4a1", new[] {
                new OpticMount(.5359,.4439,.1793,5,-1), new OpticMount(.6862,.3583,.1715,5,8), new OpticMount(.8425,.3904,.1764,5,30) } },
            { "dm_r870", new[] {
                new OpticMount(.5372,.4118,.1805,5,4), new OpticMount(.597,.3583,.1831,5,5), new OpticMount(.6408,.4332,.1773,5,21) } },
            { "dm_usp45", new[] {
                new OpticMount(.483,.385,.1865,5,4), new OpticMount(.595,.2567,.169,5,5), new OpticMount(.743,.2299,.1728,5,17) } },
            { "dm_ump45", new[] {
                new OpticMount(.4836,.3743,.1805,5,7), new OpticMount(.5592,.3422,.1776,5,12), new OpticMount(.72,.2727,.177,5,13) } },
            { "dm_m1014", new[] {
                new OpticMount(.5539,.4171,.1993,5,5), new OpticMount(.6585,.3583,.2022,5,6), new OpticMount(.5899,.3209,.1958,5,17) } },
            { "dm_mp7", new[] {
                new OpticMount(.4296,.369,.1679,5,7), new OpticMount(.5213,.3155,.1652,5,11), new OpticMount(.7072,.2727,.1647,5,13) } },
            { "dm_scar_h", new[] {
                new OpticMount(.4795,.4973,.1793,5,0), new OpticMount(.6078,.3743,.1715,5,9), new OpticMount(.7647,.3155,.1764,5,27) } },
            { "dm_glock18", new[] {
                new OpticMount(.4945,.4064,.1751,5,3), new OpticMount(.5716,.2727,.1636,5,3), new OpticMount(.73,.262,.1673,5,17) } },
            { "dm_famas_f1", new[] {
                new OpticMount(.5257,.3904,.185,5,1), new OpticMount(.6475,.2674,.177,5,11), new OpticMount(.8228,.2353,.1822,5,35) } },
            { "dm_vector", new[] {
                new OpticMount(.449,.3904,.1735,5,4), new OpticMount(.5251,.3422,.1707,5,12), new OpticMount(.7002,.2781,.1702,5,12) } },
            { "dm_deagle", new[] {
                new OpticMount(.4668,.4011,.1879,5,1), new OpticMount(.5723,.2941,.1755,5,1), new OpticMount(.7059,.2727,.1795,5,15) } },
            { "dm_aa12", new[] {
                new OpticMount(.5215,.4385,.1939,5,2), new OpticMount(.5492,.262,.1967,5,3), new OpticMount(.6376,.3316,.1905,5,12) } },
        };

        private static OpticMount ArmoryHipMount(string id, int col)
        {
            return hipOpticMounts[id][col == 0 ? 0 : col - 1];
        }

        // Clip the motion, never the optic independently. A visible muzzle does
        // not imply the receiver is on screen (notably AK and shotgun reloads).
        private void FrameHipMount(OpticMount mount, double w, double h, double angle,
            double scale, ref double cx, ref double cy)
        {
            double dx=(mount.X-.5)*w, dy=(mount.Y-.5)*h;
            double sn=Math.Sin(angle), cs=Math.Cos(angle);
            double x=cx+scale*(dx*cs-dy*sn), y=cy+scale*(dx*sn+dy*cs);
            double edge=Math.Min(RenderWidth*.45,6+.65*w*mount.Width*scale);
            cx+=Clamp(x,edge,RenderWidth-edge)-x;
            cy-=Math.Max(0,y-RenderHeight+Math.Max(78*RenderHeight/540.0,edge));
        }

        private sealed class OpticSurfaceCache
        {
            public OpticSurfaceCache() { }
            internal readonly Dictionary<Rectangle, OpticMount> Poses = new Dictionary<Rectangle, OpticMount>();
        }
        private readonly ConditionalWeakTable<Bitmap, OpticSurfaceCache> opticSurfaces = new ConditionalWeakTable<Bitmap, OpticSurfaceCache>();
        private static readonly double[] opticRearX = { .77,.68,.71,.69,.68,.70 };
        private static readonly double[] opticRearY = { .33,.30,.33,.31,.31,.32 };
        private static readonly OpticMount[][] actionOpticMounts = {
            new[] { new OpticMount(.63,.54,.055,2,-8),new OpticMount(.52,.54,.055,2),new OpticMount(.77,.625,.055,2),new OpticMount(.68,.80,.055,2),
                new OpticMount(.58,.28,.055,2,-45),new OpticMount(.48,.35,.055,2,-22),new OpticMount(.62,.28,.055,2,-45),new OpticMount(.48,.38,.055,2,-22) },
            new[] { new OpticMount(.63,.515,.055,2),new OpticMount(.528,.53,.055,2),new OpticMount(.765,.635,.055,2),new OpticMount(.578,.775,.055,2),
                new OpticMount(.57,.28,.055,2,-45),new OpticMount(.49,.34,.055,2,-22),new OpticMount(.61,.266,.055,2,-45),new OpticMount(.49,.34,.055,2,-35) },
            new[] { new OpticMount(.656,.50,.055,2),new OpticMount(.531,.537,.055,2),new OpticMount(.775,.65,.055,2),new OpticMount(.57,.79,.055,2),
                new OpticMount(.647,.278,.055,2,-45),new OpticMount(.472,.384,.055,2,45),new OpticMount(.625,.30,.055,2,-30),new OpticMount(.494,.38,.055,2,5) }
        };

        private OpticMount SeatOpticOnWeapon(Bitmap image, Rectangle source, OpticMount mount, double above = .065, double below = .19)
        {
            OpticSurfaceCache cache = opticSurfaces.GetOrCreateValue(image);
            OpticMount seated;
            if (cache.Poses.TryGetValue(source, out seated)) return seated;
            mount = SeatMount(image,source,mount,above,below);
            cache.Poses[source] = mount;
            return mount;
        }

        private static OpticMount SeatMount(Bitmap image, Rectangle source, OpticMount mount, double above, double below)
        {
            int x = Math.Max(1, Math.Min(source.Width-2, (int)(source.Width*mount.X)));
            int start = Math.Max(0, (int)(source.Height*(mount.Y-above)));
            int end = Math.Min(source.Height-2, (int)(source.Height*(mount.Y+below)));
            // Scan once at load time, at an authored receiver/rail location. Two adjacent
            // solid rows reject detached sparks; no pixel reads occur in the frame loop.
            for (int y=start; y<=end; y++)
                if (image.GetPixel(source.X+x,source.Y+y).A > 160 && image.GetPixel(source.X+x,source.Y+y+1).A > 160)
                { mount.Y = (y+1.0)/source.Height; break; }
            return mount;
        }

        private void PrewarmWeaponOpticPoses()
        {
            if (!EnsureOpticHardware()) return;
            Bitmap atlas = assets["weaponSheet"];
            int columns = MultiplayerArmory.Columns(weapons.Length);
            for (int i=0;i<columns;i++)
            {
                if (!hipOpticMounts.ContainsKey(weapons[i].Id)) continue;
                for (int row=0;row<6;row++)
                {
                    Rectangle cell = new Rectangle(i*atlas.Width/columns,row*atlas.Height/6,atlas.Width/columns,atlas.Height/6);
                    RedDotWeaponTopCached(atlas,cell);
                }
            }
            foreach(string key in new[] { "thompsonHipSprite","thompsonFiringSprite","thompsonReloadSheet" })
                if (assets.Has(key))
                {
                    Bitmap image=assets[key]; int count=key=="thompsonReloadSheet" ? 4 : 1;
                    for(int i=0;i<count;i++)
                    {
                        Rectangle source=count==4 ? new Rectangle(i*image.Width/4,0,image.Width/4,image.Height) :
                            key=="thompsonFiringSprite" ? AssetOpaqueRect(key,8) : new Rectangle(0,0,image.Width,image.Height);
                        RedDotWeaponTopCached(image,source);
                    }
                }
            foreach (string key in new[] { "playerWeaponSheet","playerWeaponPinkPistolSheet","playerWeaponRedPistolSheet",
                "thirdPersonActionsGuard","thirdPersonActionsMedic","thirdPersonActionsScavenger",
                "thirdPersonPistolPoses","thirdPersonPistolPosesPink","thirdPersonPistolPosesRed" })
                if (assets.Has(key))
                {
                    Bitmap sheet=assets[key]; int width=sheet.Width==6912 ? 192 : 320;
                    for(int y=0;y<sheet.Height;y+=320) for(int x=0;x<sheet.Width;x+=width)
                    { OpticMount mount; ThirdPersonOpticMount(sheet,new Rectangle(x,y,width,320),out mount); }
                }
        }


        private bool EnsureOpticHardware()
        {
            Bitmap image = assets != null && assets.Has("redDotHardware") ? assets["redDotHardware"] : null;
            if (image == null) return false;
            if (!ReferenceEquals(image, opticHardware))
            {
                if (illuminatedOptic != null) illuminatedOptic.Dispose();
                opticHardware = image;
                for (int i = 0; i < 6; i++)
                {
                    Rectangle cell = new Rectangle((i % 2) * image.Width / 2, (i / 2) * image.Height / 3,
                        image.Width / 2, image.Height / 3);
                    using (Bitmap part = image.Clone(cell, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        Rectangle bounds = OpaqueBounds(part, 20); bounds.Offset(cell.Location);
                        opticHardwareSources[i] = bounds;
                    }
                }
                illuminatedOptic = LitHipHardware(image, opticHardwareSources);
            }
            return true;
        }

        private static Bitmap LitHipHardware(Bitmap image, Rectangle[] cells)
        {
            Bitmap lit = image.Clone(new Rectangle(0,0,image.Width,image.Height),System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(lit))
            using (var core = new SolidBrush(Color.FromArgb(255,255,154,106)))
            using (var dot = new SolidBrush(Color.FromArgb(255,255,43,21)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (int i in new[] {0,1,5})
                {
                    Rectangle r=cells[i];
                    // Bake a soft contact shade into the foot of the AI artwork once. Keep
                    // the clear lens and the silhouette outside the foot transparent.
                    using (var shade = new GraphicsPath())
                    {
                        shade.AddEllipse(r.X+r.Width*.084f,r.Y+r.Height*.735f,r.Width*.832f,r.Height*.257f);
                        using (var shadow = new PathGradientBrush(shade))
                        {
                            shadow.CenterColor=Color.FromArgb(205,17,12,9);
                            shadow.SurroundColors=new[] {Color.Transparent};
                            g.FillPath(shadow,shade);
                        }
                    }
                    float x=r.X+r.Width*(i==1?.34f:i==5?.66f:.50f), y=r.Y+r.Height*.315f;
                    float radius=r.Width*.028f;
                    using (var halo = new GraphicsPath())
                    {
                        halo.AddEllipse(x-radius*3,y-radius*3,radius*6,radius*6);
                        using (var glow = new PathGradientBrush(halo))
                        {
                            glow.CenterColor=Color.FromArgb(230,255,37,9);
                            glow.SurroundColors=new[] {Color.FromArgb(0,255,37,9)};
                            g.FillPath(glow,halo);
                        }
                    }
                    g.FillEllipse(dot,x-radius,y-radius,2*radius,2*radius);
                    g.FillEllipse(core,x-.45f*radius,y-.45f*radius,.90f*radius,.90f*radius);
                }
            }
            return lit;
        }

        private void DrawMountedOptic(ShooterCanvas g, Rectangle destination, OpticMount mount, float alpha, RedDotSight.Artwork firstPerson = null)
        {
            if (alpha <= .02f || !EnsureOpticHardware()) return;
            Rectangle source = firstPerson != null ? new Rectangle(firstPerson.Slot*80,1920,80,64) : opticHardwareSources[mount.View];
            if (source.Width < 1 || source.Height < 1) return;
            float width = (float)(destination.Width * mount.Width) * (firstPerson != null ? .8f : 1f);
            float height = width * source.Height / source.Width;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform((float)(destination.X + destination.Width * mount.X),
                    (float)(destination.Y + destination.Height * mount.Y));
                if (mount.Angle != 0) g.RotateTransform((float)mount.Angle);
                // The clamp overlaps the receiver slightly so there is no visible floating gap.
                DrawProfiledImageAlpha(g, firstPerson != null ? assets["sighted"] : opticHardware, new Rectangle((int)(-width*.5f), (int)(-height*.84f),
                    Math.Max(1,(int)width), Math.Max(1,(int)height)), source.X, source.Y, source.Width, source.Height,
                    alpha, "drawimage_weapon");
            }
            finally { g.Restore(state); }
        }

        private void DrawHipWeaponOptic(ShooterCanvas g, Weapon weapon, Rectangle destination, int row,
            Bitmap custom, Rectangle source, float alpha)
        {
            OpticMount mount;
            if (FindRedDotArtwork(weapon) == null || !HipWeaponOpticMount(weapon,row,custom,source,out mount)) return;
            DrawMountedOptic(g, destination, mount, alpha, FindRedDotArtwork(weapon));
        }

        private bool HipWeaponOpticMount(Weapon weapon, int row, Bitmap custom, Rectangle source, out OpticMount mount)
        {
            mount = new OpticMount();
            OpticMount[] poses;
            if (!hipOpticMounts.TryGetValue(weapon.Id, out poses) || poses.Length != 6) return false;
            int pose = Math.Max(0, Math.Min(5, row));
            if (IsThompsonM1A1(weapon) && custom != null)
            {
                // Windows crops the flash sprite; Android keeps the full cell. The
                // shared artwork anchors are always measured in the uncropped cell.
                if (ReferenceEquals(custom, assets["thompsonFiringSprite"]))
                {
                    mount = poses[1];
                    mount.X = (mount.X * custom.Width - source.X) / source.Width;
                    mount.Y = (mount.Y * custom.Height - source.Y) / source.Height;
                    mount.Width *= (double)custom.Width / source.Width;
                    return true;
                }
                pose = ReferenceEquals(custom, assets["thompsonReloadSheet"]) ? 2 + source.X / source.Width : 0;
            }
            mount = poses[pose];
            return true;
        }

        private int MountedOpticTop(Weapon weapon, Bitmap image, Rectangle source)
        {
            OpticMount mount;
            Bitmap custom = ReferenceEquals(image,assets["weaponSheet"]) || image.Width == assets["weaponSheet"].Width ? null : image;
            int row = custom == null ? source.Y/source.Height : 0;
            if (!EnsureOpticHardware() || !HipWeaponOpticMount(weapon,row,custom,source,out mount)) return int.MaxValue;
            Rectangle hardware = opticHardwareSources[mount.View];
            double radians = mount.Angle*Math.PI/180;
            double height = source.Width*mount.Width*hardware.Height/hardware.Width;
            return (int)Math.Floor(source.Height*mount.Y - Math.Abs(height*Math.Cos(radians)) - Math.Abs(source.Width*mount.Width*.5*Math.Sin(radians)));
        }

        private bool RemoteOpticEquipped(RemotePlayer remote, RemoteThirdPersonDrawState state)
        {
            if (remote == null) return false;
            CoopMember member;
            if (NetworkCoopActive && coopMembers.TryGetValue(remote.Id, out member) && member.RedDots.Contains(remote.WeaponIndex)) return true;
            return state.RedDot;
        }

        private bool ThirdPersonOpticEquipped(SplitScreenPlayerState player)
        {
            if (player == null) return false;
            if (deathmatchKillCamRendering) return player.KillCamRedDot;
            return player.Weapons != null && player.WeaponIndex >= 0 && player.WeaponIndex < player.Weapons.Length && player.Weapons[player.WeaponIndex].RedDotEquipped;
        }

        private void DrawThirdPersonOptic(ShooterCanvas g, Bitmap sheet, Rectangle source, Rectangle dest, float alpha)
        {
            if (!EnsureOpticHardware()) return;
            OpticMount mount;
            if (!ThirdPersonOpticMount(sheet, source, out mount)) return;
            // Match the actual fixed-aspect sprite destination, not the caller's collision rectangle.
            int width = (int)Math.Round(dest.Height * source.Width / (double)source.Height);
            Rectangle actual = new Rectangle(dest.X + dest.Width/2 - width/2, dest.Y, width, dest.Height);
            DrawMountedOptic(g, actual, mount, alpha);
        }

        private bool ThirdPersonOpticMount(Bitmap sheet, Rectangle source, out OpticMount mount)
        {
            if (!AuthoredThirdPersonOpticMount(sheet,source,out mount)) return false;
            mount=SeatOpticOnWeapon(sheet,source,mount,.006,.04);
            return true;
        }

        private bool AuthoredThirdPersonOpticMount(Bitmap sheet, Rectangle source, out OpticMount mount)
        {
            mount = new OpticMount();
            if (sheet.Width == 6912 && source.Width == 192)
            {
                int col = source.X / 192, group = col / 3 % 6;
                bool front = col >= 18;
                mount = front ? new OpticMount(group == 0 ? .50 : .63,.34,group == 0 ? .065 : .08,group == 0 ? 4 : 2) :
                    new OpticMount(opticRearX[group],opticRearY[group],group == 0 ? .07 : .085,2,-8);
                return true;
            }
            if (source.Width != 320) return false;
            int column = source.X / 320, row = source.Y / 320;
            bool pistol = sheet.Width == 1920;
            if (pistol)
            {
                bool front = column % 2 == 1;
                mount = column < 2 ? new OpticMount(front ? .52 : .31,front ? .49 : .44,.05,front ? 4 : 3) :
                    column < 4 ? new OpticMount(front ? .50 : .12,front ? .78 : .49,.05,front ? 4 : 3) :
                    new OpticMount(front ? .59 : .66,front ? .30 : .26,.05,2,-25);
                return true;
            }
            if (row >= 2) return false; // Knife/grenade poses contain no held firearm.
            int character = ReferenceEquals(sheet,assets["thirdPersonActionsMedic"]) ? 1 : ReferenceEquals(sheet,assets["thirdPersonActionsScavenger"]) ? 2 : 0;
            mount = actionOpticMounts[character][row*4+column];
            return true;
        }
    }
}
