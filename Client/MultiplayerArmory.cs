using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    // Save indices 0..11 belong to the original combined arsenal, including Beacon.
    // New entries are append-only; progression uses their own IDs, never the pose ID.
    internal static class MultiplayerArmory
    {
        internal const int OriginalCount = 12;
        internal sealed class Entry
        {
            internal readonly string Id, Name;
            internal readonly int Pose, Level, Magazine, Reserve, Pellets;
            internal readonly double Damage, Interval, Reload, Spread, Kick;
            internal readonly bool Automatic;
            internal Entry(string key, string name, int pose, int level, int magazine, int reserve,
                double damage, double interval, double reload, double spread, double kick, int pellets = 1, bool automatic = false)
            {
                Id = "dm_" + key; Name = name; Pose = pose; Level = level;
                Magazine = magazine; Reserve = reserve; Damage = damage; Interval = interval;
                Reload = reload; Spread = spread; Kick = kick; Pellets = pellets; Automatic = automatic;
            }
        }

        // Gameplay families only. First-person artwork is keyed by the individual ID.
        // These are fictional match balance values, independent of the survival economy.
        internal static readonly Entry[] Entries = {
            new Entry("m9", "M9", 0, 2, 15, 75, 25, .16, 1.19, .020, .87),
            new Entry("mp5", "MP5", 2, 4, 30, 90, 19, .075, 1.78, .036, .86),
            new Entry("m4a1", "M4A1", 4, 7, 30, 90, 25, .085, 2.04, .030, .84),
            new Entry("r870", "Remington 870", 1, 10, 5, 30, 25, .94, 2.16, .168, 1.17, 8),
            new Entry("usp45", "USP .45", 0, 15, 12, 60, 34, .235, 1.35, .016, 1.09),
            new Entry("ump45", "UMP-45", 2, 18, 25, 100, 26, .102, 1.87, .032, 1.15),
            new Entry("svd", "Dragunov SVD", 3, 23, 10, 40, 55, .40, 2.38, .017, 1.12),
            new Entry("m1014", "M1014", 1, 28, 7, 35, 18, .465, 2.48, .206, .93, 7),
            new Entry("mp7", "MP7", 2, 32, 40, 120, 16, .061, 1.95, .045, .79),
            new Entry("scar_h", "SCAR-H", 4, 39, 20, 80, 35, .128, 2.34, .027, 1.22),
            new Entry("glock18", "Glock 18", 0, 48, 18, 72, 15, .075, 1.51, .051, 1.30, automatic:true),
            new Entry("l96a1", "L96A1", 3, 52, 5, 25, 92, 1.08, 2.54, .014, 1.35),
            new Entry("famas_f1", "FAMAS F1", 4, 60, 25, 100, 21, .068, 2.30, .039, 1.09),
            new Entry("vector", "Vector", 2, 68, 25, 100, 15, .048, 1.84, .052, 1.18),
            new Entry("deagle", "Desert Eagle", 0, 75, 7, 35, 53, .385, 1.65, .027, 1.54),
            new Entry("aa12", "AA-12", 1, 84, 8, 32, 14, .295, 2.97, .249, .81, 6, true),
            new Entry("m82", "Barrett M82", 3, 96, 5, 20, 105, 1.45, 3.46, .026, 1.65)
        };

        private static readonly Dictionary<string,Entry> ById = Index();
        private static Dictionary<string,Entry> Index()
        {
            var index = new Dictionary<string,Entry>(StringComparer.Ordinal);
            foreach (Entry entry in Entries) index.Add(entry.Id, entry);
            return index;
        }
        internal static Entry Find(string id)
        {
            Entry item;
            return id != null && ById.TryGetValue(id, out item) ? item : null;
        }
        private static readonly string[] PoseIds = { "bunker_pistol", "bunker_shotgun", "bunker_smg", "bunker_rifle", "bunker_ak47" };
        internal static string PoseId(string id)
        {
            Entry e = Find(id);
            return e == null ? id : PoseIds[e.Pose];
        }
        internal static int Column(int index, int count)
        {
            int original = Columns(count);
            return index < original ? index : Entries[index - original].Pose;
        }
        internal static int Columns(int count) { return count > OriginalCount ? count - Entries.Length : count; }

        // Box-only weapons go after each survival map's original six entries.
        // Colditz inherits the gameplay families, not wall indices or starting loadout.
        internal static void Append(NativeContent content, NativeContent bank = null)
        {
            if (bank == null) bank = content;
            foreach (Entry e in Entries)
            {
                WeaponDef basis = bank.Weapons[e.Pose];
                if (basis.Id != PoseIds[e.Pose]) throw new InvalidOperationException("Incorrect pose bank for " + e.Id);
                content.Weapons.Add(new WeaponDef {
                    Id=e.Id, Name=e.Name, Role=basis.Role, Sound=basis.Sound, MagSize=e.Magazine,
                    Reserve=e.Reserve, Damage=e.Damage, FireRate=e.Interval, Reload=e.Reload,
                    Spread=e.Spread, Pellets=e.Pellets, Falloff=basis.Falloff, MinFalloff=basis.MinFalloff,
                    HeadMult=basis.HeadMult, AdsSpread=basis.AdsSpread, ReloadCommit=basis.ReloadCommit,
                    ViewKick=basis.ViewKick*e.Kick
                });
                var weapon = content.Weapons[content.Weapons.Count-1];
                var art = ArmoryFrames.For(e.Id);
                weapon.Falloff = art.Falloff;
                weapon.AdsSpread = art.Grouping;
                weapon.ReloadCommit = art.Commit;
                weapon.ViewKick = (double.IsNaN(basis.ViewKick) ? 1.0 : basis.ViewKick) * e.Kick;
                content.WeaponSprites.Add(new WeaponSpriteDef {
                    Width=art.Width, YLift=art.Width*.78, XOffset=art.Width*(.50-art.Muzzle.X)+18,
                    Recoil=21*e.Kick, AdsWidth=440, AdsCrop=0
                });
                content.WeaponSway.Add(new WeaponSwayDef {X=3.6*e.Kick,Y=2.4*e.Kick,Speed=1.15/e.Kick,Angle=.012*e.Kick});
                var pattern = new List<RecoilPointDef>();
                foreach (var p in bank.RecoilPatterns[e.Pose])
                    pattern.Add(new RecoilPointDef { X=p.X*e.Kick, Y=p.Y*e.Kick });
                content.RecoilPatterns.Add(pattern);
            }
        }
    }
}
