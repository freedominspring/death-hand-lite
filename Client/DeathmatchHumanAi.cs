using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal enum DeathmatchBotPlan { Patrol, Duel, Flank, Withdraw, Recover, Peek, Scavenge }

    internal sealed class DeathmatchHumanBrain
    {
        internal double AimPitch, YawSpeed, PitchSpeed, Recoil, RecoilYaw;
        internal double AimErrorYaw, AimErrorPitch, AimErrorTimer, AimHeight = 0.50;
        internal double GoalX, GoalY, PlanRemaining, TacticalTimer, ScavengeTimer, MistakeRemaining, MistakeTimer;
        internal double Patience, Courage, LaneBias, Phase, Motion, Locomotion;
        internal double WeaponChangeRemaining;
        internal int PrimaryUpgrade, SidearmUpgrade;
        internal bool Ads, AimReady;
        internal DeathmatchBotPlan Plan;
        internal DeathmatchHumanBrain(DeathmatchBot bot, DeathmatchHumanBrain previous)
        {
            Patience = Habit(bot, 17); Courage = Habit(bot, 29); LaneBias = Habit(bot, 43) < 0.5 ? -1 : 1;
            Phase = Habit(bot, 71) * Math.PI * 2;
            if (previous != null) { Patience = previous.Patience; Courage = previous.Courage; LaneBias = previous.LaneBias; Phase = previous.Phase; }
            TacticalTimer = Habit(bot, 97) * 0.35;
            MistakeTimer = 3 + Habit(bot, 113) * 5;
        }
        private static double Habit(DeathmatchBot bot, uint salt)
        {
            string identity = (bot.PersistentBotId ?? bot.Id ?? "") + "|" + (bot.Username ?? "");
            uint hash = 2166136261;
            unchecked { foreach (char c in identity) hash = (hash ^ c) * 16777619; hash = (hash ^ salt) * 16777619; }
            return (hash & 65535) / 65535.0;
        }
    }

    internal struct DeathmatchBotTrace
    {
        internal int Player;
        internal DeathmatchBot Bot;
        internal double Distance, Height;
        internal bool Head;
        internal bool Hit { get { return Player > 0 || Bot != null; } }
    }

    internal sealed partial class GameForm
    {
        private void UpdateHumanDeathmatchBot(DeathmatchBot bot, double dt)
        {
            if (bot == null || BadNumber(dt)) return;
            dt = Math.Max(0, dt);
            double step = Math.Min(0.1, dt);
            bot.LastHitTimer = Math.Max(0, bot.LastHitTimer - dt);
            bot.FireCooldown = Math.Max(0, bot.FireCooldown - dt);
            bot.ReactionTimer = Math.Max(0, bot.ReactionTimer - dt);
            bot.AiTargetRefreshTimer = Math.Max(0, bot.AiTargetRefreshTimer - dt);
            bot.AiLosTimer = Math.Max(0, bot.AiLosTimer - dt);
            if (bot.RespawnTimer > 0)
            {
                bot.RespawnTimer = Math.Max(0, bot.RespawnTimer - dt);
                if (bot.RespawnTimer <= 0) RespawnDeathmatchBot(bot);
                return;
            }
            if (bot.Hp <= 0) { BeginDeathmatchBotRespawn(bot); return; }
            if (bot.DeathmatchBrain == null) InitializeDeathmatchBotLife(bot, true);
            DeathmatchBrain brain = bot.DeathmatchBrain;
            DeathmatchHumanBrain human = brain.Human;
            brain.Memory = Math.Max(0, brain.Memory - dt);
            brain.RouteTimer -= dt; brain.CoverTimer -= dt;
            brain.FireRemaining = Math.Max(0, brain.FireRemaining - dt);
            brain.BurstPause = Math.Max(0, brain.BurstPause - dt);
            human.PlanRemaining -= dt; human.TacticalTimer -= dt; human.ScavengeTimer -= dt;
            human.MistakeTimer -= dt; human.MistakeRemaining = Math.Max(0, human.MistakeRemaining - dt);
            human.WeaponChangeRemaining = Math.Max(0, human.WeaponChangeRemaining - dt);
            human.Recoil *= Math.Exp(-step * (5 + bot.AimSkill * 5));
            human.RecoilYaw *= Math.Exp(-step * 7);
            UpdateDeathmatchBotReload(bot, dt);

            double tx, ty; int index; DeathmatchBot target;
            bool hasTarget = TryGetDeathmatchBotTarget(bot, out tx, out ty, out index, out target);
            bool visible = hasTarget && index > 0 && Distance(bot.X, bot.Y, tx, ty) <= bot.AwarenessRange &&
                DeathmatchBotHasCachedShotLineOfSight(bot, tx, ty, 0.24);
            // Objective modes: a distant contact shouldn't pull a squad off its
            // assigned route. The operator holds still until hurt or forced off.
            if (SearchInPlay) {
                int slot=deathmatchBots.IndexOf(bot);
                if(slot>=0 && liteSearch.Actor==slot+2 && bot.LastHitTimer<=0 &&
                    (!visible || DistanceSquared(bot.X,bot.Y,tx,ty)>16)) {
                    human.Motion=0;human.Ads=false;bot.HasLineOfSight=false;
                    return;
                }
                bool lead=liteSearch.Carrier==slot+2 || liteSearch.Courier==slot+2;
                double radius = liteSearch.Time<9 || liteSearch.Actor==slot+2 ? 4 : lead ? 5.5 : 8;
                if (visible && Distance(bot.X,bot.Y,tx,ty)>radius) visible=false;
            }
            // Two in every three teammates rotate to score. A third may screen the approach.
            if(liteHardpoint!=null && visible && bot.LastHitTimer<=0 &&
                DistanceSquared(bot.X,bot.Y,tx,ty)>(HillRunner(bot)?25:64) &&
                !InsideHardpoint(tx,ty)) visible=false;
            if (visible)
            {
                if (!bot.HasLineOfSight || brain.SeenTarget != index)
                {
                    bot.ReactionTimer = RandomRange(bot.ReactionMin, bot.ReactionMax);
                    brain.BurstLeft = 0;
                    human.AimHeight = random.NextDouble() < bot.HeadshotChance ? 0.82 : 0.50;
                    human.AimErrorTimer = 0;
                }
                brain.SeenTarget = index; brain.LastSeenX = tx; brain.LastSeenY = ty;
                brain.Memory = DeathmatchBotTargetMemorySeconds + bot.AimSkill * 0.45;
            }
            bot.HasLineOfSight = visible; bot.TargetMemory = brain.Memory;
            bool onDuty = SearchInPlay || liteHardpoint != null;
            if (!visible && brain.Memory > 0 && !onDuty) { tx = brain.LastSeenX; ty = brain.LastSeenY; }
            else if (!visible && (onDuty || !hasTarget || index > 0))
            {
                if (SearchInPlay || liteHardpoint != null)
                {
                    PointF goal = SearchInPlay ? SearchBotGoal(bot) : HardpointBotGoal(bot);
                    // Route movement reads the plan, not the aim point. Drop stale duel/scavenge goals.
                    human.Plan = DeathmatchBotPlan.Patrol;
                    human.GoalX = goal.X; human.GoalY = goal.Y; human.PlanRemaining = 0;
                    double oldGoalX = bot.X, oldGoalY = bot.Y;
                    double remaining=Distance(bot.X, bot.Y, goal.X, goal.Y);
                    // Close long approaches at a jog, ease off close to the point.
                    double pace=SearchInPlay && liteSearch.ArmedSite>=0 ? 1.55 : remaining>6 ? 1.32 : 1;
                    if (remaining > 0.55) MoveHumanDeathmatchBot(bot, goal.X, goal.Y, false, step*pace);
                    else if (SearchInPlay) {
                        PointF a=liteSearch.Sites[0], b=liteSearch.Sites[1];
                        goal=Distance(bot.X,bot.Y,a.X,a.Y)<Distance(bot.X,bot.Y,b.X,b.Y)?a:b;
                    }
                    double travel=Distance(oldGoalX,oldGoalY,bot.X,bot.Y);
                    human.Motion=step>0?travel/step:0;human.Locomotion+=travel*4;
                    human.Ads=false;
                    Weapon objectiveWeapon=WeaponForIndex(bot.WeaponIndex);
                    if (bot.MagazineAmmo==0 && bot.ReserveAmmo>0 && bot.ReloadTimer<=0)
                        StartDeathmatchBotReload(bot,objectiveWeapon);
                    TrackDeathmatchBotAim(bot, goal.X, goal.Y, 0.52, step, false);
                    return;
                }
                if (brain.RoamTimer <= 0 || DistanceSquared(bot.X, bot.Y, brain.RoamX, brain.RoamY) < 0.5)
                {
                    if (deathmatchSpawnPoints.Count == 0) deathmatchSpawnPoints = DeathmatchArena.BuildSpawns(content, PlayerBodyRadius);
                    if (deathmatchSpawnPoints.Count == 0) return;
                    int choice = random.Next(deathmatchSpawnPoints.Count);
                    brain.RoamX = deathmatchSpawnPoints[choice].X; brain.RoamY = deathmatchSpawnPoints[choice].Y;
                    brain.RoamTimer = RandomRange(4, 8);
                }
                tx = brain.RoamX; ty = brain.RoamY;
            }
            brain.RoamTimer -= dt;
            Weapon weapon = WeaponForIndex(bot.WeaponIndex);
            double distance = Distance(bot.X, bot.Y, tx, ty);
            // Under pressure, a loaded sidearm can be preferable to finishing a long reload.
            if ((bot.ReloadTimer > 0.8 || bot.MagazineAmmo == 0) && visible && distance < 2.8 &&
                !IsDeathmatchPistolWeapon(weapon) && brain.SidearmAmmo > 0)
            { SwitchDeathmatchBotSidearm(bot); human.WeaponChangeRemaining = 1.2; }
            else if (IsDeathmatchPistolWeapon(weapon) && human.WeaponChangeRemaining <= 0 &&
                !IsDeathmatchPistolWeapon(WeaponForIndex(bot.SidearmIndex)) &&
                (brain.SidearmAmmo > 0 || !visible && brain.SidearmReserve > 0) && (!visible || distance > 3.5))
            { SwitchDeathmatchBotSidearm(bot); human.WeaponChangeRemaining = 1.2; }
            if (bot.MagazineAmmo <= 0 && bot.ReloadTimer <= 0)
            {
                if (bot.ReserveAmmo > 0) StartDeathmatchBotReload(bot, WeaponForIndex(bot.WeaponIndex));
                else if (brain.SidearmAmmo + brain.SidearmReserve > 0) SwitchDeathmatchBotSidearm(bot);
            }
            weapon = WeaponForIndex(bot.WeaponIndex);
            if (human.ScavengeTimer <= 0)
            {
                human.ScavengeTimer = 0.35 + human.Patience * 0.15;
                ScavengeDeathmatchBotAmmo(bot);
                if (!visible && brain.Memory <= 0 && bot.ReloadTimer <= 0) ChooseDeathmatchBotDrop(bot);
                weapon = WeaponForIndex(bot.WeaponIndex);
            }
            if (human.TacticalTimer <= 0)
            {
                human.TacticalTimer = 0.25 + human.Patience * 0.16;
                PlanDeathmatchBotTactics(bot, weapon, tx, ty, visible);
            }
            double oldX = bot.X, oldY = bot.Y;
            MoveHumanDeathmatchBot(bot, tx, ty, visible, step);
            human.Motion = step > 0 ? Distance(oldX, oldY, bot.X, bot.Y) / step : 0;
            human.Locomotion += Distance(oldX, oldY, bot.X, bot.Y) * 4;
            human.Ads = visible && human.Motion < 1.5 && distance > (weapon.IsShotgun ? 3.2 : 2.2);
            double aimZ = visible ? DeathmatchBotTargetAimHeight(index, target, human.AimHeight) : 0.52;
            TrackDeathmatchBotAim(bot, tx, ty, aimZ, step, visible);
            if (!visible || bot.ReloadTimer > 0 || bot.MagazineAmmo <= 0 || bot.ReactionTimer > 0 ||
                bot.FireCooldown > 0 || brain.BurstPause > 0 || human.MistakeRemaining > 0 || !human.AimReady ||
                human.Plan == DeathmatchBotPlan.Recover || human.Plan == DeathmatchBotPlan.Withdraw) return;
            if (!HasShotLineOfSight(bot.X, bot.Y, tx, ty, 0.24)) return;
            FireHumanDeathmatchBot(bot, weapon);
        }

        private void TrackDeathmatchBotAim(DeathmatchBot bot, double tx, double ty, double targetZ, double dt, bool visible)
        {
            DeathmatchHumanBrain human = bot.DeathmatchBrain.Human;
            human.AimErrorTimer -= dt;
            if (human.AimErrorTimer <= 0)
            {
                human.AimErrorTimer = 0.25 + (1 - bot.AimSkill) * 0.35;
                double error = (0.009 + Math.Pow(1 - bot.AimSkill, 2) * 0.11) * (1.0 - LiteBotPerk(bot, "steady_aim"));
                human.AimErrorYaw = RandomRange(-error, error);
                human.AimErrorPitch = RandomRange(-error * 0.6, error * 0.6);
            }
            double yaw = Math.Atan2(ty - bot.Y, tx - bot.X) + (visible ? human.AimErrorYaw + human.RecoilYaw : 0);
            double pitch = visible ? Math.Atan2(targetZ - 0.52, Math.Max(0.2, Distance(bot.X, bot.Y, tx, ty))) +
                human.AimErrorPitch + human.Recoil : 0;
            double speed = (1.4 + bot.AimSkill * 4) * (0.85 + human.Patience * 0.3), acceleration = 7 + bot.AimSkill * 16;
            double yawError = WrapAngle(yaw - bot.Angle);
            double desiredSpeed = Clamp(yawError * (5 + bot.AimSkill * 4), -speed, speed);
            human.YawSpeed += Clamp(desiredSpeed - human.YawSpeed, -acceleration * dt, acceleration * dt);
            bot.Angle = WrapAngle(bot.Angle + human.YawSpeed * dt);
            double pitchError = pitch - human.AimPitch;
            human.PitchSpeed += Clamp(Clamp(pitchError * 9, -speed, speed) - human.PitchSpeed, -acceleration * dt, acceleration * dt);
            human.AimPitch = Clamp(human.AimPitch + human.PitchSpeed * dt, -0.8, 0.8);
            human.AimReady = Math.Abs(WrapAngle(yaw - bot.Angle)) < 0.10 + (1 - bot.AimSkill) * 0.10 &&
                Math.Abs(pitch - human.AimPitch) < 0.06;
        }

        private double DeathmatchBotTargetAimHeight(int index, DeathmatchBot target, double aimHeight)
        {
            if (target != null) return aimHeight;
            SplitScreenPlayerState state = index == 2 ? splitSecondPlayer : splitScreenUpdatingSecondPlayer ? splitPlayerScratch : null;
            Stance posture = state != null ? state.Stance : stance;
            double z = state != null ? state.PlayerZ : playerZ;
            double height = posture == Stance.Prone ? 0.24 : posture == Stance.Crouch ? 0.60 : 0.90;
            return z + aimHeight / 0.90 * height;
        }

        private void PlanDeathmatchBotTactics(DeathmatchBot bot, Weapon weapon, double tx, double ty, bool visible)
        {
            DeathmatchBrain brain = bot.DeathmatchBrain;
            DeathmatchHumanBrain human = brain.Human;
            if (human.MistakeTimer <= 0)
            {
                human.MistakeTimer = RandomRange(4, 9);
                // An occasional badly timed hesitation, not a per-frame dice roll.
                if (visible && random.NextDouble() < bot.MistakeRate * 2) human.MistakeRemaining = RandomRange(0.22, 0.65);
            }
            bool defensive = bot.ReloadTimer > 0 || bot.Hp < 32 && human.Courage < 0.85 && (!SearchInPlay || bot.LastHitTimer>0);
            if (human.Plan == DeathmatchBotPlan.Withdraw && DistanceSquared(bot.X, bot.Y, human.GoalX, human.GoalY) < 0.18)
            { human.Plan = DeathmatchBotPlan.Recover; human.PlanRemaining = Math.Max(human.PlanRemaining, 0.6); }
            if (defensive)
            {
                if ((human.Plan == DeathmatchBotPlan.Withdraw || human.Plan == DeathmatchBotPlan.Recover) &&
                    human.PlanRemaining > 0 && !IsBlocked(human.GoalX, human.GoalY, PlayerBodyRadius, true))
                {
                    if (DistanceSquared(bot.X, bot.Y, human.GoalX, human.GoalY) < 0.18) human.Plan = DeathmatchBotPlan.Recover;
                    return;
                }
                double dx = 0, dy = 0;
                DeathmatchCoverDirection(bot, tx, ty, ref dx, ref dy);
                if (brain.CoverFound)
                {
                    human.GoalX = brain.CoverX; human.GoalY = brain.CoverY;
                    human.Plan = DistanceSquared(bot.X, bot.Y, human.GoalX, human.GoalY) < 0.18 ?
                        DeathmatchBotPlan.Recover : DeathmatchBotPlan.Withdraw;
                    human.PlanRemaining = 0.8 + human.Patience;
                    return;
                }
            }
            if (human.PlanRemaining > 0)
            {
                if (human.Plan == DeathmatchBotPlan.Scavenge && visible) human.PlanRemaining = 0;
                else if (human.Plan == DeathmatchBotPlan.Recover && !defensive)
                {
                    if (TryDeathmatchBotPeek(bot, brain.LastSeenX, brain.LastSeenY))
                    { human.Plan = DeathmatchBotPlan.Peek; human.PlanRemaining = 0.7 + human.Patience; return; }
                    else human.PlanRemaining = 0;
                }
                else return;
            }
            if (human.Plan == DeathmatchBotPlan.Peek && brain.CoverFound && human.Patience > 0.65 &&
                !IsBlocked(brain.CoverX, brain.CoverY, PlayerBodyRadius, true))
            {
                human.Plan = DeathmatchBotPlan.Withdraw; human.GoalX = brain.CoverX; human.GoalY = brain.CoverY;
                human.PlanRemaining = 1.4; return;
            }
            human.Plan = visible ? DeathmatchBotPlan.Duel : DeathmatchBotPlan.Patrol;
            human.GoalX = tx; human.GoalY = ty;
            human.PlanRemaining = 0.65 + human.Patience * 0.65;
            if (visible && !defensive && human.Patience > 0.65 && Distance(bot.X, bot.Y, tx, ty) > 3)
            {
                double coverDx = 0, coverDy = 0;
                DeathmatchCoverDirection(bot, tx, ty, ref coverDx, ref coverDy);
                if (brain.CoverFound)
                {
                    human.Plan = DeathmatchBotPlan.Withdraw; human.GoalX = brain.CoverX; human.GoalY = brain.CoverY;
                    human.PlanRemaining = 1.4; return;
                }
            }
            if (!visible || defensive || bot.Personality == "anchor") return;
            // A bounded local flank chooses a reachable alternate angle, not hidden target data.
            if (bot.Personality == "hunter" || bot.Personality == "rusher" || human.Courage > 0.65)
            {
                double a = Math.Atan2(ty - bot.Y, tx - bot.X) + human.LaneBias * 0.8;
                double x = bot.X + Math.Cos(a) * 1.65, y = bot.Y + Math.Sin(a) * 1.65;
                if (!IsBlocked(x, y, PlayerBodyRadius, true) && HasShotLineOfSight(bot.X, bot.Y, x, y, 0.05))
                { human.GoalX = x; human.GoalY = y; human.Plan = DeathmatchBotPlan.Flank; human.PlanRemaining = 1.2; }
            }
        }

        private bool TryDeathmatchBotPeek(DeathmatchBot bot, double tx, double ty)
        {
            DeathmatchHumanBrain human = bot.DeathmatchBrain.Human;
            double angle = Math.Atan2(ty - bot.Y, tx - bot.X);
            for (int i = 0; i < 4; i++)
            {
                double side = (i % 2 == 0 ? human.LaneBias : -human.LaneBias);
                double a = angle + side * Math.PI * 0.5;
                double reach = i < 2 ? 0.65 : 1.1;
                double x = bot.X + Math.Cos(a) * reach, y = bot.Y + Math.Sin(a) * reach;
                if (IsBlocked(x, y, PlayerBodyRadius, true) || !HasShotLineOfSight(bot.X, bot.Y, x, y, 0.05) ||
                    !HasShotLineOfSight(x, y, tx, ty, 0.24)) continue;
                human.GoalX = x; human.GoalY = y; return true;
            }
            return false;
        }

        private bool HillRunner(DeathmatchBot bot)
        {
            return (deathmatchBots.IndexOf(bot)/2+liteHardpoint.Site)%3!=2;
        }

        private void MoveHumanDeathmatchBot(DeathmatchBot bot, double tx, double ty, bool visible, double dt)
        {
            DeathmatchHumanBrain human = bot.DeathmatchBrain.Human;
            double dx = human.GoalX - bot.X, dy = human.GoalY - bot.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (human.Plan == DeathmatchBotPlan.Recover || distance < 0.18 && human.Plan != DeathmatchBotPlan.Duel) return;
            bool direct = visible && human.Plan == DeathmatchBotPlan.Duel;
            if (direct)
            {
                Weapon weapon = WeaponForIndex(bot.WeaponIndex);
                double gap = Clamp(bot.DesiredRange + (weapon.IsShotgun ? -1 : weapon.IsRifle ? 1 : 0), 1.5, 6.4);
                dx = tx - bot.X; dy = ty - bot.Y; distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance < 0.01) return;
                double forward = distance > gap + 0.6 ? 1 : distance < gap - 0.7 ? -0.7 : 0;
                if (bot.ReloadTimer > 0 || bot.Hp < 32) forward = -0.85;
                double strafe = human.MistakeRemaining > 0 ? 0 : human.LaneBias * bot.StrafeSkill *
                    Math.Sin(combatTime * (1.5 + human.Courage) + human.Phase);
                double mx = dx / distance * forward - dy / distance * strafe;
                dy = dy / distance * forward + dx / distance * strafe; dx = mx;
            }
            else DeathmatchRouteDirection(bot, human.GoalX, human.GoalY, ref dx, ref dy);
            if(liteHardpoint!=null && visible && bot.Hp>=40 && bot.ReloadTimer<=0 &&
                HillRunner(bot) && InsideHardpoint(bot.X,bot.Y) &&
                !InsideHardpoint(bot.X+dx*.32,bot.Y+dy*.32)){
                PointF anchor=HardpointBotGoal(bot);
                dx=anchor.X-bot.X;dy=anchor.Y-bot.Y;
            }
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.01) return;
            double speed = (0.88 + bot.MovementSkill * 0.78) * dt * (bot.ReloadTimer > 0 ? 0.78 : 1);
            double divisor = direct ? Math.Max(1, len) : len;
            TryMoveDeathmatchBot(bot, dx / divisor * speed, dy / divisor * speed);
        }

        private DeathmatchBotTrace TraceDeathmatchBotShot(DeathmatchBot shooter, double yaw, double pitch)
        {
            DeathmatchBotTrace hit = new DeathmatchBotTrace { Distance = 24 };
            ConsiderDeathmatchBotRay(shooter, playerX, playerY, playerZ, stance, playerHp,
                playerRespawnTimer > 0 || playerDownAnnounced, 1, null, yaw, pitch, ref hit);
            if (splitScreenActive && splitSecondPlayer != null)
            {
                SplitScreenPlayerState p = splitSecondPlayer;
                ConsiderDeathmatchBotRay(shooter, p.X, p.Y, p.PlayerZ, p.Stance, p.Hp,
                    p.RespawnTimer > 0 || p.DownAnnounced, 2, null, yaw, pitch, ref hit);
            }
            foreach (DeathmatchBot other in deathmatchBots)
                if (other != null && !ReferenceEquals(other, shooter))
                    ConsiderDeathmatchBotRay(shooter, other.X, other.Y, 0, Stance.Stand, other.Hp,
                        other.RespawnTimer > 0, 0, other, yaw, pitch, ref hit);
            return hit;
        }

        private void ConsiderDeathmatchBotRay(DeathmatchBot shooter, double x, double y, double z, Stance posture,
            double hp, bool dead, int player, DeathmatchBot bot, double yaw, double pitch, ref DeathmatchBotTrace hit)
        {
            if (dead || hp <= 0 || BadNumber(yaw) || BadNumber(pitch)) return;
            double dx = x - shooter.X, dy = y - shooter.Y, cx = Math.Cos(yaw), cy = Math.Sin(yaw);
            double along = dx * cx + dy * cy, lateral = dx * cy - dy * cx;
            const double radius = 0.34;
            if (along <= 0 || Math.Abs(lateral) > radius) return;
            double half = Math.Sqrt(radius * radius - lateral * lateral);
            double entry = Math.Max(0.02, along - half), exit = Math.Min(hit.Distance, along + half);
            double height = posture == Stance.Prone ? 0.24 : posture == Stance.Crouch ? 0.60 : 0.90;
            double slope = Math.Tan(pitch);
            // Intersect the horizontal cylinder and vertical body intervals at the same point.
            if (Math.Abs(slope) < 1e-9)
            {
                if (0.52 < z || 0.52 > z + height) return;
            }
            else
            {
                double low = (z - 0.52) / slope, high = (z + height - 0.52) / slope;
                entry = Math.Max(entry, Math.Min(low, high)); exit = Math.Min(exit, Math.Max(low, high));
            }
            if (entry > exit || entry >= hit.Distance ||
                !HasShotLineOfSight(shooter.X, shooter.Y, shooter.X + cx * entry, shooter.Y + cy * entry, 0.01)) return;
            double shotZ = 0.52 + slope * entry;
            hit = new DeathmatchBotTrace { Player = player, Bot = bot, Distance = entry,
                Height = shotZ, Head = shotZ >= z + height * 0.83 && Math.Abs(lateral) < radius * 0.65 };
        }

        private void FireHumanDeathmatchBot(DeathmatchBot bot, Weapon weapon)
        {
            if (bot == null || bot.Hp <= 0 || bot.RespawnTimer > 0 || bot.ReloadTimer > 0 || bot.MagazineAmmo <= 0) return;
            DeathmatchBrain brain = bot.DeathmatchBrain;
            DeathmatchHumanBrain human = brain.Human;
            if (brain.BurstLeft <= 0) brain.BurstLeft = weapon.IsAutomatic ? random.Next(2, 6) : 1;
            bot.MagazineAmmo--; bot.ShotsFired++; brain.FireRemaining = 0.18;
            bot.FireCooldown = Math.Max(weapon.FireRate, DeathmatchBotFireDelay(weapon) * bot.FireDelayScale * RandomRange(0.86, 1.14));
            if (--brain.BurstLeft <= 0 && weapon.IsAutomatic)
                brain.BurstPause = RandomRange(0.16, 0.55) * (1.3 - bot.AimSkill * 0.45);
            AddDeathmatchGunfireCue(bot.X, bot.Y, weapon, bot.Id, true);
            PlayDeathmatchWeaponReportAt(bot.WeaponIndex, false, bot.X, bot.Y);
            int pellets = Math.Max(1, Math.Min(8, weapon.Pellets));
            double spread = weapon.Spread * (human.Ads ? WeaponAdsSpreadMultiplier(bot.WeaponIndex) : 1);
            double totalDamage = DeathmatchBotDamage(weapon);
            bool anyHit = false, anyHead = false;
            for (int i = 0; i < pellets; i++)
            {
                DeathmatchBotTrace hit = TraceDeathmatchBotShot(bot, bot.Angle + RandomRange(-spread, spread),
                    human.AimPitch + RandomRange(-spread * 0.35, spread * 0.35));
                if (!hit.Hit) continue;
                anyHit = true; anyHead |= hit.Head;
                double damage = totalDamage * LiteBotWeaponMultiplier(bot, weapon) / pellets * (hit.Head ? 1.42 : 1) *
                    (1 + ClampInt(human.PrimaryUpgrade, 0, WeaponDamageUpgradeMaxLevel) * WeaponDamageUpgradeStep);
                if (hit.Bot != null) ApplyDeathmatchBotDamageToBot(bot, hit.Bot, damage, hit.Head, weapon, false);
                else ApplyDeathmatchBotDamageToTarget(hit.Player, damage, hit.Head, bot.Username, bot.WeaponIndex, false);
            }
            if (anyHit) bot.ShotsHit++;
            if (anyHead) bot.Headshots++;
            human.Recoil = Math.Min(0.12, human.Recoil + (weapon.IsShotgun ? 0.045 : weapon.IsRifle ? 0.027 : 0.015));
            human.RecoilYaw = Clamp(human.RecoilYaw + RandomRange(-0.006, 0.006), -0.025, 0.025);
            if (bot.MagazineAmmo <= 0) StartDeathmatchBotReload(bot, weapon);
        }

        private void ChooseDeathmatchBotDrop(DeathmatchBot bot)
        {
            DeathmatchHumanBrain human = bot.DeathmatchBrain.Human;
            if (human.WeaponChangeRemaining > 0 || human.Plan == DeathmatchBotPlan.Recover || human.Plan == DeathmatchBotPlan.Withdraw) return;
            RebuildPickupSpatialIndexIfNeeded();
            List<Pickup> candidates = pickupSpatialIndex.Query(bot.X, bot.Y, 3, nearbyPickups);
            Pickup choice = null; double best = 0;
            Weapon held = WeaponForIndex(bot.WeaponIndex);
            bool replaceStowed = IsDeathmatchPistolWeapon(held);
            Weapon carried = replaceStowed ? WeaponForIndex(bot.SidearmIndex) : held;
            int carriedAmmo = replaceStowed ? bot.DeathmatchBrain.SidearmAmmo + bot.DeathmatchBrain.SidearmReserve :
                bot.MagazineAmmo + bot.ReserveAmmo;
            double carriedSupply = Clamp(carriedAmmo / (double)Math.Max(1, carried.MagSize), 0, 4);
            double carriedPreference = carried.IsRifle == (human.Patience > 0.6) ? 1.3 : 0;
            foreach (Pickup drop in candidates)
            {
                if (drop.Kind != PickupKind.Weapon || drop.Life <= 0 || drop.WeaponIndex < 0 || drop.WeaponIndex >= weapons.Length ||
                    drop.WeaponIndex == bot.WeaponIndex || drop.WeaponIndex == bot.SidearmIndex || drop.WeaponAmmo + drop.WeaponReserve <= 0 ||
                    IsDeathmatchPistolWeapon(WeaponForIndex(drop.WeaponIndex)) || !HasShotLineOfSight(bot.X, bot.Y, drop.X, drop.Y, 0.01)) continue;
                Weapon offered = WeaponForIndex(drop.WeaponIndex);
                double offeredSupply = Clamp((drop.WeaponAmmo + drop.WeaponReserve) / (double)Math.Max(1, offered.MagSize), 0, 4);
                double improvement = (IsDeathmatchPistolWeapon(carried) ? 3 : 0) + (carriedAmmo < 8 ? 2 : 0) +
                    (offered.IsRifle == (human.Patience > 0.6) ? 1.3 : 0) - carriedPreference +
                    (offeredSupply - carriedSupply) * 0.7;
                if (improvement < 0.5) continue;
                double score = improvement - Distance(bot.X, bot.Y, drop.X, drop.Y) * 0.4;
                if (score > best) { best = score; choice = drop; }
            }
            if (choice == null) return;
            if (DistanceSquared(bot.X, bot.Y, choice.X, choice.Y) > 0.76 * 0.76)
            {
                human.Plan = DeathmatchBotPlan.Scavenge; human.PlanRemaining = 1;
                human.GoalX = choice.X; human.GoalY = choice.Y; return;
            }
            // Keep the sidearm. If it is held, replace the stowed primary instead.
            int outgoing = replaceStowed ? bot.SidearmIndex : bot.WeaponIndex;
            int ammo = replaceStowed ? bot.DeathmatchBrain.SidearmAmmo : bot.MagazineAmmo;
            int reserve = replaceStowed ? bot.DeathmatchBrain.SidearmReserve : bot.ReserveAmmo;
            int upgrade = replaceStowed ? human.SidearmUpgrade : human.PrimaryUpgrade;
            if (replaceStowed)
            {
                bot.SidearmIndex = choice.WeaponIndex;
                bot.DeathmatchBrain.SidearmAmmo = Math.Min(WeaponForIndex(choice.WeaponIndex).MagSize, choice.WeaponAmmo);
                bot.DeathmatchBrain.SidearmReserve = choice.WeaponReserve; human.SidearmUpgrade = choice.WeaponUpgradeLevel;
                SwitchDeathmatchBotSidearm(bot);
            }
            else
            {
                bot.WeaponIndex = choice.WeaponIndex; bot.MagazineAmmo = Math.Min(WeaponForIndex(choice.WeaponIndex).MagSize, choice.WeaponAmmo);
                bot.ReserveAmmo = choice.WeaponReserve; human.PrimaryUpgrade = choice.WeaponUpgradeLevel;
            }
            pickups.Remove(choice); pickupSpatialDirty = true;
            AddDeathmatchWeaponDrop(bot.X, bot.Y, outgoing, ammo, reserve, upgrade, bot.Id, false, true);
            bot.FireCooldown = Math.Max(bot.FireCooldown, 0.45); bot.ReloadTimer = 0; bot.Pickups++;
            human.WeaponChangeRemaining = 4;
            human.PlanRemaining = 0;
        }
    }
}
