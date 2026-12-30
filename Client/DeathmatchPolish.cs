using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed class DeathmatchBrain
    {
        internal int SpawnPrimary, SpawnSidearm, SidearmAmmo, SidearmReserve;
        internal double LastSeenX, LastSeenY, Memory, BurstPause;
        internal double RoamX, RoamY, RoamTimer, RouteTimer;
        internal double CoverTimer, CoverX, CoverY;
        internal double FireRemaining;
        internal bool CoverFound;
        internal int SeenTarget = int.MinValue, BurstLeft, RouteCursor;
        internal int[] Parents, Queue;
        internal int Head, Tail, Goal = -1, Start = -1;
        internal bool Searching;
        internal DeathmatchHumanBrain Human;
        internal int NavigationRevision;
        internal readonly List<int> Route = new List<int>();
    }

    internal sealed partial class GameForm
    {
        private NativeContent deathmatchNavigationContent;
        private bool[] deathmatchNavigationClear;
        private byte[] deathmatchNavigationEdges;
        private int deathmatchNavigationRevision;
        private static readonly int[] dmRouteDx = { 1, -1, 0, 0 };
        private static readonly int[] dmRouteDy = { 0, 0, 1, -1 };
        private static readonly double[] dmMoveProbes = { 0.48, -0.48, 0.92, -0.92, 1.42, -1.42, Math.PI };

        private void InitializeDeathmatchBotLife(DeathmatchBot bot, bool firstLife)
        {
            if (firstLife || bot.DeathmatchBrain == null)
                bot.DeathmatchBrain = new DeathmatchBrain { SpawnPrimary = bot.WeaponIndex, SpawnSidearm = bot.SidearmIndex };
            DeathmatchBrain old = bot.DeathmatchBrain;
            bot.DeathmatchBrain = new DeathmatchBrain { SpawnPrimary = old.SpawnPrimary, SpawnSidearm = old.SpawnSidearm,
                Human = new DeathmatchHumanBrain(bot, old.Human) };
            bot.WeaponIndex = old.SpawnPrimary;
            bot.SidearmIndex = old.SpawnSidearm;
            Weapon primary = WeaponForIndex(bot.WeaponIndex), sidearm = WeaponForIndex(bot.SidearmIndex);
            bot.MagazineAmmo = primary.MagSize;
            bot.ReserveAmmo = Math.Max(primary.StartReserve, primary.MagSize * 2);
            bot.DeathmatchBrain.SidearmAmmo = sidearm.MagSize;
            bot.DeathmatchBrain.SidearmReserve = Math.Max(sidearm.StartReserve, sidearm.MagSize * 2);
            bot.ReloadTimer = 0;
        }

        private void UpdatePolishedDeathmatchBot(DeathmatchBot bot, double dt)
        {
            UpdateHumanDeathmatchBot(bot, dt);
        }

        private void StartDeathmatchBotReload(DeathmatchBot bot, Weapon weapon)
        {
            if (bot.ReloadTimer > 0 || bot.ReserveAmmo <= 0 || bot.MagazineAmmo >= weapon.MagSize) return;
            bot.ReloadTimer = Math.Max(0.4, weapon.ReloadTime);
            if (SearchInPlay && WatchingCrew(bot)) audio.Play("reload");
            bot.DeathmatchBrain.BurstLeft = 0;
        }

        private void UpdateDeathmatchBotReload(DeathmatchBot bot, double dt)
        {
            if (bot.ReloadTimer <= 0) return;
            bot.ReloadTimer = Math.Max(0, bot.ReloadTimer - dt);
            if (bot.ReloadTimer > 0) return;
            int load = Math.Min(Math.Max(0, WeaponForIndex(bot.WeaponIndex).MagSize - bot.MagazineAmmo), bot.ReserveAmmo);
            bot.MagazineAmmo += load; bot.ReserveAmmo -= load;
        }

        private void SwitchDeathmatchBotSidearm(DeathmatchBot bot)
        {
            DeathmatchBrain brain = bot.DeathmatchBrain;
            int index = bot.WeaponIndex, magazine = bot.MagazineAmmo, reserveAmmo = bot.ReserveAmmo;
            bot.WeaponIndex = bot.SidearmIndex; bot.MagazineAmmo = brain.SidearmAmmo; bot.ReserveAmmo = brain.SidearmReserve;
            bot.SidearmIndex = index; brain.SidearmAmmo = magazine; brain.SidearmReserve = reserveAmmo;
            int upgrade = brain.Human.PrimaryUpgrade;
            brain.Human.PrimaryUpgrade = brain.Human.SidearmUpgrade; brain.Human.SidearmUpgrade = upgrade;
            bot.ReloadTimer = 0;
            bot.FireCooldown = Math.Max(bot.FireCooldown, 0.45); brain.BurstLeft = 0;
        }

        private void ScavengeDeathmatchBotAmmo(DeathmatchBot bot)
        {
            // Same inventory/partial-ammo rules as players; scan spatial neighbours only.
            RebuildPickupSpatialIndexIfNeeded();
            List<Pickup> candidates = pickupSpatialIndex.Query(bot.X, bot.Y, 0.76, nearbyPickups);
            foreach (Pickup drop in candidates)
            {
                bool held = drop.WeaponIndex == bot.WeaponIndex;
                if (drop.Kind != PickupKind.Weapon || !held && drop.WeaponIndex != bot.SidearmIndex || drop.Life <= 0 ||
                    DistanceSquared(bot.X, bot.Y, drop.X, drop.Y) > 0.76 * 0.76 || !HasLineOfSight(bot.X, bot.Y, drop.X, drop.Y)) continue;
                Weapon weapon = WeaponForIndex(drop.WeaponIndex);
                int reserve = held ? bot.ReserveAmmo : bot.DeathmatchBrain.SidearmReserve;
                int gained = Math.Min(drop.WeaponAmmo + drop.WeaponReserve, Math.Max(0, Math.Max(weapon.StartReserve, weapon.MagSize * 8) - reserve));
                if (held) bot.ReserveAmmo += gained;
                else bot.DeathmatchBrain.SidearmReserve += gained;
                SpendDeathmatchDropAmmo(drop, gained);
                // Preserve the empty gun so a player can still deliberately take it.
            }
        }

        private void EnsureDeathmatchNavigation()
        {
            if (ReferenceEquals(content, deathmatchNavigationContent) && deathmatchNavigationClear != null) return;
            deathmatchNavigationContent = content;
            deathmatchNavigationRevision++;
            int count = content.MapW * content.MapH;
            deathmatchNavigationClear = new bool[count]; deathmatchNavigationEdges = new byte[count];
            for (int y = 0; y < content.MapH; y++) for (int x = 0; x < content.MapW; x++)
                deathmatchNavigationClear[y * content.MapW + x] = !IsBlocked(x + 0.5, y + 0.5, PlayerBodyRadius, true);
            for (int y = 1; y < content.MapH - 1; y++) for (int x = 1; x < content.MapW - 1; x++)
            {
                int cell = y * content.MapW + x;
                if (!deathmatchNavigationClear[cell]) continue;
                for (int d = 0; d < 4; d++)
                {
                    int next = (y + dmRouteDy[d]) * content.MapW + x + dmRouteDx[d];
                    if (deathmatchNavigationClear[next] && !IsBlocked(x + 0.5 + dmRouteDx[d] * 0.5,
                        y + 0.5 + dmRouteDy[d] * 0.5, PlayerBodyRadius, true)) deathmatchNavigationEdges[cell] |= (byte)(1 << d);
                }
            }
        }

        private void DeathmatchRouteDirection(DeathmatchBot bot, double tx, double ty, ref double dx, ref double dy)
        {
            EnsureDeathmatchNavigation();
            DeathmatchBrain brain = bot.DeathmatchBrain;
            if (brain.NavigationRevision != deathmatchNavigationRevision)
            {
                brain.NavigationRevision = deathmatchNavigationRevision;
                brain.Searching = false; brain.Route.Clear(); brain.RouteCursor = 0; brain.RouteTimer = 0;
            }
            int w = content.MapW, h = content.MapH;
            int x = ClampInt((int)bot.X, 0, w - 1), y = ClampInt((int)bot.Y, 0, h - 1);
            int gx = ClampInt((int)tx, 0, w - 1), gy = ClampInt((int)ty, 0, h - 1), goal = gy * w + gx;
            if (!deathmatchNavigationClear[goal])
            {
                double best = double.MaxValue;
                for (int yy = Math.Max(1, gy - 2); yy <= Math.Min(h - 2, gy + 2); yy++)
                for (int xx = Math.Max(1, gx - 2); xx <= Math.Min(w - 2, gx + 2); xx++)
                    if (deathmatchNavigationClear[yy * w + xx] && DistanceSquared(xx + 0.5, yy + 0.5, tx, ty) < best)
                    { goal = yy * w + xx; best = DistanceSquared(xx + 0.5, yy + 0.5, tx, ty); }
            }
            if (!brain.Searching && (brain.Goal != goal || brain.RouteTimer <= 0 && brain.RouteCursor >= brain.Route.Count))
            {
                if (brain.Parents == null || brain.Parents.Length != deathmatchNavigationClear.Length)
                { brain.Parents = new int[deathmatchNavigationClear.Length]; brain.Queue = new int[brain.Parents.Length]; }
                for (int i = 0; i < brain.Parents.Length; i++) brain.Parents[i] = -1;
                brain.Start = y * w + x; brain.Goal = goal; brain.Head = 0; brain.Tail = 1;
                brain.Queue[0] = brain.Start; brain.Parents[brain.Start] = brain.Start;
                brain.Searching = true; brain.RouteTimer = RandomRange(0.8, 1.3);
            }
            int routeBias=SearchInPlay || liteHardpoint!=null ? Math.Max(0,deathmatchBots.IndexOf(bot))/2%4 :
                (brain.Human!=null && brain.Human.LaneBias<0 ? 2 : 0);
            // Incremental BFS: at most 64 cells per bot/tick, reused arrays, no teleportation.
            for (int budget = 64; brain.Searching && brain.Head < brain.Tail && budget > 0; budget--)
            {
                int cell = brain.Queue[brain.Head++];
                if (cell == brain.Goal)
                {
                    brain.Route.Clear();
                    while (cell != brain.Start) { brain.Route.Add(cell); cell = brain.Parents[cell]; }
                    brain.Route.Reverse(); brain.RouteCursor = 0; brain.Searching = false; break;
                }
                for (int lane = 0; lane < 4; lane++)
                {
                    int d = (lane + routeBias) % 4;
                    if ((deathmatchNavigationEdges[cell] & (1 << d)) == 0) continue;
                    int next = cell + dmRouteDx[d] + dmRouteDy[d] * w;
                    if (brain.Parents[next] >= 0) continue;
                    if (next != brain.Goal && DistanceSquared(next % w + 0.5, next / w + 0.5, bot.X, bot.Y) < 9 &&
                        BlockedByOtherDeathmatchBody(bot, next % w + 0.5, next / w + 0.5, bot.X, bot.Y)) continue;
                    brain.Parents[next] = cell; brain.Queue[brain.Tail++] = next;
                }
            }
            if (brain.Searching && brain.Head >= brain.Tail) { brain.Searching = false; brain.Route.Clear(); }
            while (brain.RouteCursor < brain.Route.Count)
            {
                int cell = brain.Route[brain.RouteCursor];
                double nx = cell % w + 0.5, ny = cell / w + 0.5;
                if (DistanceSquared(bot.X, bot.Y, nx, ny) < 0.14 * 0.14) { brain.RouteCursor++; continue; }
                if (cell != brain.Goal && brain.RouteTimer <= 0 && BlockedByOtherDeathmatchBody(bot, nx, ny, bot.X, bot.Y))
                { brain.Route.Clear(); brain.RouteCursor = 0; brain.Goal = -1; break; }
                dx = nx - bot.X; dy = ny - bot.Y; return;
            }
        }

        private void DeathmatchCoverDirection(DeathmatchBot bot, double tx, double ty, ref double dx, ref double dy)
        {
            DeathmatchBrain brain = bot.DeathmatchBrain;
            if (brain.CoverTimer <= 0)
            {
                brain.CoverTimer = RandomRange(0.65, 1.1); brain.CoverFound = false;
                double away = Math.Atan2(bot.Y - ty, bot.X - tx);
                for (int i = 0; i < 7; i++)
                {
                    double angle = away + (i % 2 == 0 ? 1 : -1) * (i / 2) * 0.5;
                    double cx = bot.X + Math.Cos(angle) * 1.2, cy = bot.Y + Math.Sin(angle) * 1.2;
                    if (!IsBlocked(cx, cy, PlayerBodyRadius, true) && HasShotLineOfSight(bot.X, bot.Y, cx, cy, 0.05) &&
                        !HasShotLineOfSight(tx, ty, cx, cy, 0.05))
                    { brain.CoverFound = true; brain.CoverX = cx; brain.CoverY = cy; break; }
                }
            }
            if (brain.CoverFound) { dx = brain.CoverX - bot.X; dy = brain.CoverY - bot.Y; }
        }

        private static void SpendDeathmatchDropAmmo(Pickup drop, int amount)
        {
            int reserveTaken = Math.Min(Math.Max(0, drop.WeaponReserve), amount);
            drop.WeaponReserve -= reserveTaken;
            drop.WeaponAmmo = Math.Max(0, drop.WeaponAmmo - (amount - reserveTaken));
        }

        private Pickup NearestDeathmatchDrop(double x, double y, double range, Weapon[] ownerLoadout = null)
        {
            if (ownerLoadout == null) ownerLoadout = weapons;
            Pickup nearest = null; double distance = range * range;
            foreach (Pickup drop in pickups)
            {
                if (drop.Kind != PickupKind.Weapon || drop.Life <= 0 || drop.WeaponIndex < 0 || drop.WeaponIndex >= weapons.Length) continue;
                Weapon owned = ownerLoadout[drop.WeaponIndex];
                if (owned.Owned && (drop.WeaponAmmo + drop.WeaponReserve <= 0 ||
                    owned.Reserve >= Math.Max(owned.StartReserve, owned.MagSize * 8))) continue;
                double d = DistanceSquared(x, y, drop.X, drop.Y);
                if (d < distance && HasLineOfSight(x, y, drop.X, drop.Y)) { nearest = drop; distance = d; }
            }
            return nearest;
        }

        private bool TryLocalDeathmatchWeaponPickup()
        {
            if (NetworkDeathmatchActive || playerHp <= 0 || playerRespawnTimer > 0) return false;
            Pickup drop = NearestDeathmatchDrop(playerX, playerY, 1.65);
            if (drop == null) return false;
            Weapon incoming = weapons[drop.WeaponIndex];
            if (incoming.Owned)
            {
                if (!CollectDeathmatchWeaponDropForPrimary(drop)) SetMessage("Ammo full", 0.8);
                return true;
            }
            if (CountCarriedDeathmatchWeapons(weapons) >= DeathmatchMaxCarriedWeapons)
            {
                Weapon outgoing = weapons[weaponIndex];
                // Drop at the player's feet, preserving the exact magazine/reserve/upgrade.
                AddDeathmatchWeaponDrop(playerX, playerY, weaponIndex, outgoing.Ammo, outgoing.Reserve,
                    outgoing.DamageUpgradeLevel, profile.UserId, false, !IsDeathmatchPistolWeapon(outgoing));
                outgoing.Owned = false; outgoing.Ammo = outgoing.Reserve = outgoing.DamageUpgradeLevel = 0;
            }
            incoming.Owned = true; incoming.Ammo = Math.Min(incoming.MagSize, Math.Max(0, drop.WeaponAmmo));
            incoming.Reserve = Math.Min(Math.Max(incoming.StartReserve, incoming.MagSize * 8), Math.Max(0, drop.WeaponReserve));
            incoming.DamageUpgradeLevel = ClampInt(drop.WeaponUpgradeLevel, 0, WeaponDamageUpgradeMaxLevel);
            weaponIndex = drop.WeaponIndex; ammo = incoming.Ammo; reserve = incoming.Reserve;
            CancelDeathmatchPickupActions();
            incoming.Recoil = incoming.RecoilHold = incoming.Pump = incoming.KickX = incoming.KickY = 0;
            incoming.RecoilStep = 0;
            pickups.Remove(drop); pickupSpatialDirty = true;
            SetMessage("Picked up " + incoming.Name, 1); audio.Play("pickup");
            return true;
        }

        private void CancelDeathmatchPickupActions()
        {
            double previousFire = fireCooldown, previousMelee = meleeCooldown;
            CancelNetworkCombatActions();
            fireCooldown = Math.Max(0.15, previousFire);
            meleeCooldown = previousMelee;
        }

        private bool DeathmatchPickupPrompt(double x, double y, Weapon[] loadout, int active, out string title, out string detail)
        {
            title = detail = "";
            Pickup drop = NearestDeathmatchDrop(x, y, 1.65, loadout);
            if (drop == null) return false;
            title = "Take " + DeathmatchDropWeaponName(drop);
            detail = loadout[drop.WeaponIndex].Owned ? "Collect matching ammo" :
                CountCarriedDeathmatchWeapons(loadout) >= DeathmatchMaxCarriedWeapons ? "Swap " + loadout[active].Name : "Pick up weapon";
            return true;
        }
    }
}
