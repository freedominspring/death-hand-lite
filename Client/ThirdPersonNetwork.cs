using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    internal sealed class ThirdPersonNetworkPacket
    {
        private static readonly ConditionalWeakTable<RemotePlayer, ThirdPersonNetworkPacket> packets =
            new ConditionalWeakTable<RemotePlayer, ThirdPersonNetworkPacket>();
        internal string Scope, PistolSkin, Stance, Action;
        internal long Sequence, ActionSequence;
        internal int WeaponIndex;
        internal bool Moving, RedDot;
        internal double ReceivedAt, Age, ActionAge, ActionDuration;

        internal static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        // Only call on authenticated server snapshot responses, never on relayed world events.
        internal static void Attach(RemotePlayer remote, Dictionary<string, object> payload)
        {
            if (remote == null) return;
            Dictionary<string, object> p = GameForm.NetObject(payload, "presentation");
            if (p == null) return;
            double seq = GameForm.NetNumber(p, "seq", -1);
            string scope = GameForm.NetText(p, "scope");
            if (seq < 1 || seq > 9007199254740991d || seq != Math.Floor(seq) || scope.Length == 0 || scope.Length > 160) return;
            string skin = GameForm.NetText(p, "pistolSkin");
            string action = GameForm.NetText(p, "action");
            double max = ActionLimit(action);
            ThirdPersonNetworkPacket packet = new ThirdPersonNetworkPacket {
                Scope = scope, Sequence = (long)seq,
                WeaponIndex = (int)GameForm.NetNumber(payload, "weaponIndex", -1),
                PistolSkin = skin == "pink_pistol" || skin == "red_pistol" ? skin : "",
                Stance = GameForm.NetText(p, "stance", "stand"), Action = max > 0 ? action : "",
                Moving = GameForm.NetBool(p, "moving"), RedDot = GameForm.NetBool(p, "redDot"), ReceivedAt = Now,
                Age = Bounded(GameForm.NetNumber(p, "ageMs", 60000) / 1000, 0, 60),
                ActionAge = Bounded(GameForm.NetNumber(p, "actionAgeMs", 60000) / 1000, 0, 60),
                ActionDuration = Bounded(GameForm.NetNumber(p, "actionDurationMs") / 1000, 0, max),
                ActionSequence = (long)Bounded(GameForm.NetNumber(p, "actionSeq"), 0, 9007199254740991d)
            };
            lock (packets) { packets.Remove(remote); packets.Add(remote, packet); }
        }

        internal static ThirdPersonNetworkPacket Get(RemotePlayer remote)
        {
            ThirdPersonNetworkPacket packet;
            lock (packets) return remote != null && packets.TryGetValue(remote, out packet) ? packet : null;
        }

        internal static double ActionLimit(string action)
        {
            return action == "fire" ? 0.18 : action == "reload" ? 6.0 : action == "melee" ? 0.38 : action == "throw" ? 0.46 : 0;
        }
        internal static double Bounded(double value, double min, double max) { return Math.Max(min, Math.Min(max, value)); }
    }

    internal sealed class RemoteThirdPersonDrawState
    {
        internal string PistolSkin = "", State = "idle", Stance = "stand", Action = "";
        internal bool Moving, RedDot;
        internal int LocomotionFrame;
        internal double LocomotionSeconds, ActionSeconds, ActionDurationSeconds, ActionProgress;
        internal double FireRemaining, ReloadRemaining, ReloadTotal, MeleeRemaining, ThrowRemaining, ThrowTotal;
    }

    internal sealed partial class GameForm
    {
        private sealed class RemoteThirdPersonAppearance
        {
            internal ThirdPersonNetworkPacket Packet;
            internal double WalkStarted, ActionStarted;
            internal long ActionSequence;
        }

        private readonly Dictionary<string, RemoteThirdPersonAppearance> remoteThirdPerson =
            new Dictionary<string, RemoteThirdPersonAppearance>(StringComparer.Ordinal);
        private string thirdPersonNetworkScope = "";
        private int thirdPersonActionSequence;
        private string thirdPersonSentAction = "";
        private double thirdPersonSentRemaining, thirdPersonFireUntil;

        private void ResetThirdPersonNetwork()
        {
            remoteThirdPerson.Clear();
            thirdPersonNetworkScope = "";
            thirdPersonActionSequence = 0;
            thirdPersonSentAction = "";
            thirdPersonSentRemaining = thirdPersonFireUntil = 0;
        }

        private void RecordThirdPersonFire()
        {
            thirdPersonFireUntil = ThirdPersonNetworkPacket.Now + 0.18;
            thirdPersonActionSequence++;
        }

        // UI thread only. No skin identity is sent by the client.
        private Dictionary<string, object> CaptureThirdPersonNetwork()
        {
            double duration = 0, remaining = 0;
            string action = "";
            if (playerHp > 0)
            {
                if (throwTimer > 0) { action = "throw"; duration = throwDuration; remaining = throwTimer; }
                else if (meleeTimer > 0) { action = "melee"; duration = MeleeAnimationSeconds; remaining = meleeTimer; }
                else if (reloadTimer > 0) { action = "reload"; duration = reloadDuration; remaining = reloadTimer; }
                else if (thirdPersonFireUntil > ThirdPersonNetworkPacket.Now)
                { action = "fire"; duration = 0.18; remaining = thirdPersonFireUntil - ThirdPersonNetworkPacket.Now; }
            }
            if (action != thirdPersonSentAction || remaining > thirdPersonSentRemaining + 0.02) thirdPersonActionSequence++;
            thirdPersonSentAction = action; thirdPersonSentRemaining = remaining;
            return new Dictionary<string, object> {
                { "action", action }, { "actionSeq", thirdPersonActionSequence },
                { "weaponIndex", weaponIndex }, { "redDot", weaponIndex >= 0 && weaponIndex < weapons.Length && weapons[weaponIndex].RedDotEquipped },
                { "actionDurationMs", Math.Max(0, Math.Min(6000, duration * 1000)) },
                { "actionAgeMs", Math.Max(0, Math.Min(6000, (duration - remaining) * 1000)) }
            };
        }

        private RemoteThirdPersonDrawState GetRemoteThirdPersonDrawState(RemotePlayer remote)
        {
            RemoteThirdPersonDrawState result = new RemoteThirdPersonDrawState();
            if (remote == null || string.IsNullOrEmpty(remote.Id)) return result;
            result.Stance = remote.Stance == "prone" ? "prone" : remote.Stance == "crouch" ? "crouch" : "stand";
            result.State = result.Stance == "stand" ? "idle" : result.Stance;
            string scope = string.IsNullOrEmpty(online.StartNonce) ? online.LobbyCode : online.StartNonce;
            string ownerScope = profile.ServerUrl + "|" + profile.UserId + "|" + scope;
            if (ownerScope != thirdPersonNetworkScope)
            {
                remoteThirdPerson.Clear(); thirdPersonNetworkScope = ownerScope;
            }
            double now = ThirdPersonNetworkPacket.Now;
            ThirdPersonNetworkPacket packet = ThirdPersonNetworkPacket.Get(remote);
            RemoteThirdPersonAppearance appearance;
            remoteThirdPerson.TryGetValue(remote.Id, out appearance);
            if (packet != null && packet.Scope == scope && now - packet.ReceivedAt <= 3 &&
                (appearance == null || packet.Sequence > appearance.Packet.Sequence))
            {
                if (appearance == null)
                {
                    // Session membership is bounded on the server; cap stale client entries as well.
                    if (remoteThirdPerson.Count >= 64) remoteThirdPerson.Clear();
                    appearance = new RemoteThirdPersonAppearance();
                    remoteThirdPerson[remote.Id] = appearance;
                }
                bool wasMoving = appearance.Packet != null && appearance.Packet.Moving &&
                    now - appearance.Packet.ReceivedAt + appearance.Packet.Age <= 0.4;
                if (packet.Moving && !wasMoving) appearance.WalkStarted = packet.ReceivedAt - Math.Min(0.4, packet.Age);
                if (appearance.Packet == null || packet.ActionSequence > appearance.ActionSequence)
                {
                    appearance.ActionSequence = packet.ActionSequence;
                    appearance.ActionStarted = packet.ReceivedAt - packet.ActionAge;
                }
                appearance.Packet = packet;
            }
            if (appearance == null || now - appearance.Packet.ReceivedAt > 3) return result;
            packet = appearance.Packet;
            result.PistolSkin = RemoteDirectionalPlayerSkin(remote, packet.PistolSkin);
            result.RedDot = remote.Hp > 0 && packet.RedDot && packet.WeaponIndex == remote.WeaponIndex;
            if (remote.Hp <= 0) return result;
            result.Stance = packet.Stance == "prone" ? "prone" : packet.Stance == "crouch" ? "crouch" : "stand";
            result.Moving = packet.Moving && now - packet.ReceivedAt + packet.Age <= 0.4;
            result.LocomotionSeconds = result.Moving ? Math.Max(0, now - appearance.WalkStarted) : 0;
            result.LocomotionFrame = result.Moving ? (int)(result.LocomotionSeconds * 7.0 % 3) : 0;
            result.ActionSeconds = Math.Max(0, now - appearance.ActionStarted);
            result.ActionDurationSeconds = packet.ActionDuration;
            result.Action = result.ActionSeconds < packet.ActionDuration ? packet.Action : "";
            result.ActionProgress = packet.ActionDuration > 0 ? Math.Min(1, result.ActionSeconds / packet.ActionDuration) : 0;
            double remaining = Math.Max(0, result.ActionDurationSeconds - result.ActionSeconds);
            if (result.Action == "fire") result.FireRemaining = remaining;
            else if (result.Action == "reload") { result.ReloadRemaining = remaining; result.ReloadTotal = packet.ActionDuration; }
            else if (result.Action == "melee") result.MeleeRemaining = remaining;
            else if (result.Action == "throw") { result.ThrowRemaining = remaining; result.ThrowTotal = packet.ActionDuration; }
            result.State = result.Action.Length > 0 ? result.Action : result.Stance != "stand" ? result.Stance : result.Moving ? "walk" : "idle";
            return result;
        }

        private Bitmap RemotePlayerSheet(RemotePlayer remote)
        {
            return RemotePlayerSheet(remote, GetRemoteThirdPersonDrawState(remote));
        }

        private Bitmap RemotePlayerSheet(RemotePlayer remote, RemoteThirdPersonDrawState state)
        {
            Weapon active = RemoteThirdPersonWeapon(remote);
            if (PinkPistolSkinAppliesToWeapon(active))
            {
                if (state.PistolSkin == "red_pistol") return PlayerWeaponCardSkinSheet("red", "playerWeaponRedPistolSheet", true);
                if (state.PistolSkin == "pink_pistol") return PlayerWeaponCardSkinSheet("pink", "playerWeaponPinkPistolSheet", false);
            }
            return assets.Has("playerWeaponSheet") ? assets["playerWeaponSheet"] : null;
        }

        private Weapon RemoteThirdPersonWeapon(RemotePlayer remote)
        {
            return remote != null && weapons != null && remote.WeaponIndex >= 0 && remote.WeaponIndex < weapons.Length
                ? weapons[remote.WeaponIndex] : null;
        }

        private string RemoteDirectionalPlayerSkin(RemotePlayer remote, string skin)
        {
            if (!PinkPistolSkinAppliesToWeapon(RemoteThirdPersonWeapon(remote))) return "";
            return skin == "red_pistol" || skin == "pink_pistol" ? skin : "";
        }
    }

    internal sealed partial class NativeServerClient
    {
        public NativeServerResult SendThirdPersonSnapshot(string lobbyCode, double x, double y, double angle, double pitch,
            double hp, double armor, int wave, int score, int weaponIndex, string stance, bool thirdPerson,
            Dictionary<string, object> presentation)
        {
            Dictionary<string, object> payload = IdentityPayload();
            payload["lobbyCode"] = lobbyCode; payload["x"] = x; payload["y"] = y;
            payload["angle"] = angle; payload["pitch"] = pitch; payload["hp"] = hp; payload["armor"] = armor;
            payload["wave"] = wave; payload["score"] = score; payload["weaponIndex"] = weaponIndex;
            payload["stance"] = stance; payload["thirdPerson"] = thirdPerson; payload["presentation"] = presentation;
            return ResultFromResponse(Post("/api/native/session/snapshot", payload));
        }
    }
}

