using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly WeaponWheel[] wheels = { new WeaponWheel(), new WeaponWheel() };
        private WeaponWheel CurrentWheel { get { return wheels[ActiveSplitPlayerIndex()-1]; } }

        private sealed class WeaponWheel
        {
            internal const int PageSize = 8;
            internal const double Delay = .25;
            internal bool Pending, Open;
            private double time;
            internal int Page, Count, Choice = -1;
            internal int[] Slots = new int[PageSize];
            internal int First { get { return Page*PageSize; } }
            internal int Visible { get { return Math.Min(PageSize, Count-First); } }
            internal int Pages { get { return (Count+PageSize-1)/PageSize; } }
            internal double Origin { get { return Visible == 2 ? Math.PI : -Math.PI/2; } }

            internal void Clear()
            {
                Pending=Open=false;
                time=0;
                Choice=-1;
                Page=Count=0;
            }

            internal void Press() { Clear(); Pending=true; }

            internal void Update(double dt, Weapon[] guns, int held, double x, double y, int turn)
            {
                if (!Pending || (time += dt) < Delay) return;
                Count=0;
                if (Slots.Length < guns.Length) Array.Resize(ref Slots,guns.Length);
                for (int i=0; i<guns.Length; i++) if (guns[i].Owned)
                {
                    if (!Open && i==held) Page=Count/PageSize;
                    Slots[Count++]=i;
                }
                if (Count==0) { Clear(); return; }
                Open=true;
                Page=(Page+turn+Pages)%Pages;
                double radius=x*x+y*y;
                if (radius < .28*.28 || turn!=0) Choice=-1;
                else if (radius >= .45*.45)
                {
                    double segment=(Math.Atan2(y,x)-Origin)*Visible/(2*Math.PI);
                    Choice=First+((int)Math.Floor(segment+.5)+Visible*2)%Visible;
                }
                if (Choice>=Count) Choice=-1;
            }
        }

        private bool HandleWheel(double dt)
        {
            var wheel=CurrentWheel;
            if (playerHp<=0 || ControllerButtonDown(NativeXInput.Back)) { wheel.Clear(); return false; }
            bool y=ControllerButtonDown(NativeXInput.Y);
            bool b=ControllerButtonPressed(NativeXInput.B);
            if (wheel.Open && b) { wheel.Clear(); return true; }
            if ((y && (b || controllerBActionPending)) ||
                (ControllerButtonDown(NativeXInput.B) && (ControllerButtonPressed(NativeXInput.Y) || wheel.Pending)))
            {
                wheel.Clear();
                controllerBComboTimer=0;
                controllerBActionPending=false;
                HandleAmuletHealKey();
                return true;
            }
            if (ControllerButtonPressed(NativeXInput.Y)) wheel.Press();
            if (!wheel.Pending) return false;
            if (!y)
            {
                int pick=wheel.Choice<0 ? -1 : wheel.Slots[wheel.Choice];
                bool open=wheel.Open;
                wheel.Clear();
                if (!open) SwitchOwnedWeapon(1);
                else if (pick>=0 && pick<weapons.Length && pick!=weaponIndex && weapons[pick].Owned) SwitchWeapon(pick);
                return open;
            }
            bool right=controllerState.RightX*controllerState.RightX+controllerState.RightY*controllerState.RightY>=.28*.28;
            int turn=(ControllerButtonPressed(NativeXInput.RightShoulder)?1:0)-(ControllerButtonPressed(NativeXInput.LeftShoulder)?1:0);
            wheel.Update(dt,weapons,weaponIndex,right?controllerState.RightX:controllerState.LeftX,
                right?-controllerState.RightY:-controllerState.LeftY,turn);
            return wheel.Open;
        }

        private static string WheelLabel(string name)
        {
            switch(name)
            {
                case "Remington 870": return "R870";
                case "Webley Mk VI": return "Webley";
                case "Captured MP40": return "MP40";
                case "Captured Kar98k": return "Kar98k";
                case "Sten Mk II": return "Sten";
                case "Lee-Enfield No.4": return "No.4";
                case "Thompson M1A1": return "M1A1";
                case "Desert Eagle": return "D. Eagle";
                case "Barrett M82": return "M82";
                case "Dragunov SVD": return "SVD";
                default: return name;
            }
        }

        private void DrawWeaponWheel(ShooterCanvas g, Rectangle area, int seat, Weapon[] guns, int held)
        {
            WeaponWheel wheel=wheels[seat];
            if (!wheel.Open || paused || gameOver || guns==null) return;
            float x=area.Left+area.Width*.5f, y=area.Top+area.Height*.5f;
            float r=Math.Min(194,Math.Min(area.Width*.46f,area.Height*.398f));
            float size=r/194;
            var gold=drawCache.Brush(Color.FromArgb(255,246,202,107));
            var dark=drawCache.Brush(Color.FromArgb(250,14,20,26));
            var white=drawCache.Brush(Color.White);
            var mint=drawCache.Brush(Color.FromArgb(255,101,232,207));
            g.FillRectangle(drawCache.Brush(Color.FromArgb(94,2,6,10)),area);
            g.FillEllipse(dark,x-r,y-r,r*2,r*2);
            var small=drawCache.Font(10*size,FontStyle.Bold);
            var large=drawCache.Font(14*size,FontStyle.Bold);
            int count=wheel.Visible;
            double step=2*Math.PI/count;
            for (int j=0;j<count;j++)
            {
                int slot=wheel.First+j, index=wheel.Slots[slot];
                bool selected=slot==wheel.Choice;
                double angle=wheel.Origin+step*j;
                var ink=selected ? dark : (index==held ? mint : white);
                var fill=selected ? gold : drawCache.Brush(Color.FromArgb(255,37,50,62));
                // Convex segments keep the ring compatible with the GPU triangle fan.
                int slices=48/count;
                for (int k=0;k<slices;k++)
                {
                    double a=angle-step*.5+.016+(step-.032)*k/slices;
                    double b=angle-step*.5+.016+(step-.032)*(k+1)/slices;
                    float u=r*(float)Math.Cos(a),v=r*(float)Math.Sin(a),m=r*(float)Math.Cos(b),n=r*(float)Math.Sin(b);
                    g.FillPolygon(fill,new[]{new PointF(x+u,y+v),new PointF(x+m,y+n),
                        new PointF(x+m*.55f,y+n*.55f),new PointF(x+u*.55f,y+v*.55f)});
                }
                float cx=x+(float)Math.Cos(angle)*r*.77f,cy=y+(float)Math.Sin(angle)*r*.77f;
                var gun=guns[index];
                DrawClippedText(g,WheelLabel(gun.Name),small,ink,new RectangleF(cx-r*.22f,cy-18*size,r*.44f,18*size),StringAlignment.Center);
                DrawClippedText(g,gun.Ammo+" / "+gun.Reserve,small,ink,new RectangleF(cx-r*.22f,cy,r*.44f,18*size),StringAlignment.Center);
            }
            int target=wheel.Choice<0 ? held : wheel.Slots[wheel.Choice];
            var current=guns[target];
            string status=wheel.Choice<0?"SELECT":target==held?"EQUIPPED":"RELEASE TO EQUIP";
            DrawClippedText(g,status,small,gold,new RectangleF(x-r*.46f,y-46*size,r*.92f,20*size),StringAlignment.Center);
            DrawClippedText(g,current.Name,current.Name.Length>14?small:large,white,new RectangleF(x-r*.49f,y-19*size,r*.98f,26*size),StringAlignment.Center);
            DrawClippedText(g,current.Ammo+" / "+current.Reserve,large,mint,new RectangleF(x-r*.45f,y+11*size,r*.90f,26*size),StringAlignment.Center);
            string footer=(wheel.Pages>1?"LB  "+(wheel.Page+1)+" / "+wheel.Pages+"  RB     |     ":"")+"B  Cancel";
            g.FillRectangle(dark,x-r*.70f,y+r+4,r*1.4f,24*size);
            DrawClippedText(g,footer,small,white,new RectangleF(x-r*.70f,y+r+6,r*1.4f,22*size),StringAlignment.Center);
        }
    }
}
