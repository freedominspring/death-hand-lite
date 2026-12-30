using System;
using System.Collections.Generic;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal struct CombatantHit
    {
        internal double Until, Angle;
        internal void Start(double now, double angle) { Until = now + .24; Angle = angle; }
        internal double Pulse(double now)
        {
            double t = 1 - (Until - now) / .24;
            if (t <= 0 || t >= 1) return 0;
            return t < .22 ? t / .22 : Math.Pow((1 - t) / .78, 2);
        }
    }

    internal sealed class FallenCombatant
    {
        internal double X, Y, Facing, Angle, Born, Reach, Height;
        internal int Character;
        internal Weapon Weapon;
        internal string Skin;
    }

    internal sealed partial class GameForm
    {
        private readonly CombatantHit[] seatHit = new CombatantHit[2];
        private readonly List<FallenCombatant> fallenCombatants = new List<FallenCombatant>(32);
        private readonly PointF[] fallenQuad = new PointF[4];

        private void SeatImpact(int seat, double x, double y, double facing, string attacker)
        {
            var bot = FindDeathmatchBotByName(attacker);
            double angle = facing + Math.PI;
            if (bot != null) angle = Math.Atan2(y - bot.Y, x - bot.X);
            else if (splitScreenActive && splitSecondPlayer != null)
            {
                var other = seat == 0 ? splitSecondPlayer : splitScreenUpdatingSecondPlayer ? splitPlayerScratch : null;
                angle = Math.Atan2(y - (other == null ? playerY : other.Y), x - (other == null ? playerX : other.X));
            }
            seatHit[seat].Start(combatTime, angle);
        }

        private void SaveFallen(double x, double y, double facing, CombatantHit hit, int character, Weapon weapon, string skin, Stance posture)
        {
            double angle = hit.Until >= combatTime && hit.Until > 0 ? hit.Angle : facing + Math.PI;
            double reach = .94;
            while (reach > .1 && (TileBlockedAt(x + Math.Cos(angle)*reach, y + Math.Sin(angle)*reach, .16)
                || SolidPropBlocksSegment(x,y,x + Math.Cos(angle)*reach,y + Math.Sin(angle)*reach,.14,false))) reach -= .12;
            if (fallenCombatants.Count == 32) fallenCombatants.RemoveAt(0);
            fallenCombatants.Add(new FallenCombatant { X=x,Y=y,Facing=facing,Angle=angle,Born=combatTime,Character=character,
                Weapon=weapon,Skin=skin,Reach=Math.Max(.06,reach),Height=posture==Stance.Prone?.31:posture==Stance.Crouch?.69:.96 });
        }

        private void SaveFallenSeat(int seat, SplitScreenPlayerState state)
        {
            if (state == null) {
                SaveFallen(playerX, playerY, playerAngle, seatHit[seat], seat==1 && splitSecondPlayer!=null?splitSecondPlayer.Character:profile.Character,
                    WeaponForIndex(weaponIndex), PrimaryProfileHasRedPistolSkin()?"red_pistol":PrimaryProfileHasPinkPistolSkin()?"pink_pistol":"", stance);
            } else {
                var w = state.Weapons!=null && state.WeaponIndex>=0 && state.WeaponIndex<state.Weapons.Length?state.Weapons[state.WeaponIndex]:null;
                SaveFallen(state.X,state.Y,state.Angle,seatHit[seat],state.Character,w,
                    SplitScreenPlayerHasRedPistolSkin(state,w)?"red_pistol":SplitScreenPlayerHasPinkPistolSkin(state,w)?"pink_pistol":"",state.Stance);
            }
        }

        private void DrawFallenCombatant(Graphics g, SpriteProjection projection)
        {
            var b = projection.Fallen;
            DirectionalActorFrame frame; int dir;
            if (!TryDirectionalPlayerFrame(b.Character,b.Weapon,b.Skin,b.X,b.Y,b.Facing,out frame,out dir)) return;
            double t=profile.ReduceMotion?1:Clamp((combatTime-b.Born)/.48,0,1);
            double tip=t*t*(3-2*t)*Math.PI*.5;
            double vx=renderCameraX-b.X, vy=renderCameraY-b.Y;
            double len=Math.Max(.001,Math.Sqrt(vx*vx+vy*vy));
            double side=Math.Cos(b.Angle)*(-vx/len)+Math.Sin(b.Angle)*(-vy/len)>=0?1:-1;
            double wx=Lerp(vy/len,-Math.Sin(b.Angle)*side,t)*.38, wy=Lerp(-vx/len,Math.Cos(b.Angle)*side,t)*.38;
            for(int i=0;i<4;i++) {
                double v=(i<2?frame.FootFraction:frame.FootFraction-1), u=i==0||i==3?-1:1;
                ProjectedPoint point;
                if(!ProjectWorldPoint(b.X+wx*u+Math.Cos(b.Angle)*b.Reach*Math.Sin(tip)*v,
                    b.Y+wy*u+Math.Sin(b.Angle)*b.Reach*Math.Sin(tip)*v,
                    .015+b.Height*Math.Cos(tip)*v,out point)) return;
                fallenQuad[i]=new PointF(point.X,point.Y);
            }
            if (Math.Abs((fallenQuad[1].X-fallenQuad[0].X)*(fallenQuad[3].Y-fallenQuad[0].Y)-
                (fallenQuad[1].Y-fallenQuad[0].Y)*(fallenQuad[3].X-fallenQuad[0].X))<.5) return;
            DrawTexturedQuad(g,frame.Image,frame.Source,fallenQuad,1f,1,false,Color.Empty);
        }
    }
}
