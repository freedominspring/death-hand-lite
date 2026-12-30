using System;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class CombatClass
    {
        public string Id = "";
        public string Name = "";
        public string Mode = "horde_survival";
        public string MapId = "bunker";
        public string PrimaryId = "";
        public string SidearmId = "";
        public string[] PerkIds = new string[0];
        public string[] RedDotWeaponIds = new string[0];

        public Dictionary<string, object> ToPayload()
        {
            Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "id", Id }, { "name", Name }, { "mode", Mode }, { "mapId", MapId },
                { "primaryId", PrimaryId }, { "sidearmId", SidearmId },
                { "perkIds", PerkIds == null ? null : (string[])PerkIds.Clone() },
                { "redDotWeaponIds", RedDotWeaponIds == null ? null : (string[])RedDotWeaponIds.Clone() }
            };
            if (FromPayload(payload) == null) throw new ArgumentException("Invalid combat class.");
            return payload;
        }

        public static CombatClass FromPayload(object value)
        {
            IDictionary<string, object> data = value as IDictionary<string, object>;
            if (data == null || data.Count != 8 || !CombatProgressionRules.SafeObject(data)) return null;
            string id, name, mode, map, primary, sidearm;
            if (!CombatProgressionRules.StringField(data, "id", out id) ||
                !CombatProgressionRules.ValidClassId(id) ||
                !CombatProgressionRules.StringField(data, "name", out name) ||
                string.IsNullOrWhiteSpace(name) || name.Length > 32 || HasControl(name) ||
                !CombatProgressionRules.StringField(data, "mode", out mode) ||
                !CombatProgressionRules.StringField(data, "mapId", out map) ||
                !CombatProgressionRules.ValidContext(mode, map) ||
                !CombatProgressionRules.StringField(data, "primaryId", out primary) ||
                !CombatProgressionRules.StringField(data, "sidearmId", out sidearm) ||
                !CombatProgressionRules.IsWeaponId(primary) || CombatProgressionRules.IsSidearm(primary) ||
                !CombatProgressionRules.IsSidearm(sidearm) || primary == sidearm ||
                (mode == "horde_survival" && (!CombatProgressionRules.IsMapWeapon(primary, map) || !CombatProgressionRules.IsMapWeapon(sidearm, map)))) return null;
            string[] perks, dots;
            if (!ReadIds(data, "perkIds", out perks) || !ReadIds(data, "redDotWeaponIds", out dots)) return null;
            foreach (string perk in perks) if (CombatProgressionRules.PerkUnlockLevel(perk) == 0) return null;
            foreach (string dot in dots) if (dot != primary && dot != sidearm) return null;
            return new CombatClass { Id = id, Name = name, Mode = mode, MapId = map, PrimaryId = primary,
                SidearmId = sidearm, PerkIds = perks, RedDotWeaponIds = dots };
        }

        public CombatClass DeepClone() { return FromPayload(ToPayload()); }

        private static bool HasControl(string text)
        {
            foreach (char c in text) if (char.IsControl(c)) return true;
            return false;
        }

        private static bool ReadIds(IDictionary<string, object> data, string key, out string[] values)
        {
            values = null;
            object raw;
            if (!data.TryGetValue(key, out raw)) return false;
            IList items = raw as IList;
            if (items == null || items.Count > 2) return false;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            values = new string[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                string id = items[i] as string;
                if (!CombatProgressionRules.SafeId(id) || !seen.Add(id)) return false;
                values[i] = id;
            }
            return true;
        }
    }

    internal sealed class CombatProgression
    {
        public Dictionary<string, int> WeaponXp = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> PerkXp = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<CombatClass> Classes = new List<CombatClass>();
        public Dictionary<string, string> Selected = new Dictionary<string, string>(StringComparer.Ordinal);

        public static CombatProgression FromPayload(object value)
        {
            CombatProgression result = new CombatProgression();
            IDictionary<string, object> data = value as IDictionary<string, object>;
            if (data == null || !CombatProgressionRules.SafeObject(data)) return result;
            object raw;
            if (data.TryGetValue("weaponXp", out raw)) result.WeaponXp = CombatProgressionRules.ReadXpMap(raw, false);
            if (data.TryGetValue("perkXp", out raw)) result.PerkXp = CombatProgressionRules.ReadXpMap(raw, true);
            IList classes = data.TryGetValue("classes", out raw) ? raw as IList : null;
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (classes != null)
            {
                for (int i = 0; i < Math.Min(classes.Count, 256); i++)
                {
                    CombatClass item = CombatClass.FromPayload(classes[i]);
                    if (item == null) continue;
                    string key = CombatProgressionRules.SelectedKey(item.Mode, item.MapId);
                    if (ids.Contains(key + ":" + item.Id)) continue;
                    int count;
                    counts.TryGetValue(key, out count);
                    if (count >= CombatProgressionRules.MaxClassesPerContext) continue;
                    counts[key] = count + 1;
                    ids.Add(key + ":" + item.Id);
                    result.Classes.Add(item);
                }
            }
            IDictionary<string, object> selected = data.TryGetValue("selected", out raw) ? raw as IDictionary<string, object> : null;
            if (selected != null && CombatProgressionRules.SafeObject(selected))
            {
                foreach (KeyValuePair<string, object> pair in selected)
                {
                    string id = pair.Value as string;
                    foreach (CombatClass item in result.Classes)
                        if (item.Id == id && pair.Key == CombatProgressionRules.SelectedKey(item.Mode, item.MapId)) { result.Selected[pair.Key] = id; break; }
                }
            }
            return result;
        }

        internal static bool IsPayload(object value)
        {
            IDictionary<string, object> data = value as IDictionary<string, object>;
            if (data == null || !CombatProgressionRules.SafeObject(data)) return false;
            object weapons, perks, classes, selected;
            return data.TryGetValue("weaponXp", out weapons) && weapons is IDictionary<string, object> &&
                data.TryGetValue("perkXp", out perks) && perks is IDictionary<string, object> &&
                data.TryGetValue("classes", out classes) && classes is IList &&
                data.TryGetValue("selected", out selected) && selected is IDictionary<string, object>;
        }

        public Dictionary<string, object> ToPayload()
        {
            List<object> classes = new List<object>();
            if (Classes != null) foreach (CombatClass item in Classes)
            {
                if (item == null) continue;
                try { classes.Add(item.ToPayload()); }
                catch (ArgumentException) { }
            }
            Dictionary<string, object> selected = new Dictionary<string, object>(StringComparer.Ordinal);
            if (Selected != null) foreach (KeyValuePair<string, string> pair in Selected) selected[pair.Key] = pair.Value;
            Dictionary<string, object> raw = new Dictionary<string, object> {
                { "weaponXp", CombatProgressionRules.XpPayload(WeaponXp, false) },
                { "perkXp", CombatProgressionRules.XpPayload(PerkXp, true) },
                { "classes", classes.ToArray() }, { "selected", selected }
            };
            CombatProgression clean = FromPayload(raw);
            classes.Clear();
            foreach (CombatClass item in clean.Classes) classes.Add(item.ToPayload());
            selected.Clear();
            foreach (KeyValuePair<string, string> pair in clean.Selected) selected[pair.Key] = pair.Value;
            raw["classes"] = classes.ToArray();
            raw["selected"] = selected;
            return raw;
        }

        public CombatProgression DeepClone() { return FromPayload(ToPayload()); }
        public CombatProgression Clone() { return DeepClone(); }

        public int GetWeaponXp(string id) { return CombatProgressionRules.IsWeaponId(id) ? CombatProgressionRules.SafeXp(WeaponXp, id) : 0; }
        public int GetPerkXp(string id) { return CombatProgressionRules.PerkUnlockLevel(id) == 0 ? 0 : CombatProgressionRules.SafeXp(PerkXp, id); }
        public void AddWeaponXp(string id, int amount) { if (CombatProgressionRules.IsWeaponId(id)) CombatProgressionRules.AddXp(WeaponXp, id, amount); }
        public void AddPerkXp(string id, int amount) { if (CombatProgressionRules.PerkUnlockLevel(id) != 0) CombatProgressionRules.AddXp(PerkXp, id, amount); }

        public CombatClass FindClass(string id)
        {
            if (Classes == null || !CombatProgressionRules.SafeId(id)) return null;
            foreach (CombatClass item in Classes) if (item != null && item.Id == id) return item;
            return null;
        }

        public CombatClass FindClass(string id, string mode, string mapId)
        {
            if (Classes == null || !CombatProgressionRules.ValidClassId(id) || !CombatProgressionRules.ValidContext(mode, mapId)) return null;
            foreach (CombatClass item in Classes) if (item != null && item.Id == id && item.Mode == mode && item.MapId == mapId) return item;
            return null;
        }

        public CombatClass SelectedClass(string mode, string mapId)
        {
            string key = CombatProgressionRules.SelectedKey(mode, mapId), id;
            if (key.Length == 0 || Selected == null || !Selected.TryGetValue(key, out id)) return null;
            CombatClass item = FindClass(id, mode, mapId);
            return item != null && item.Mode == mode && item.MapId == mapId ? item : null;
        }

        public bool SelectClass(string id, string mode, string mapId)
        {
            CombatClass item = FindClass(id, mode, mapId);
            if (!CombatProgressionRules.ValidContext(mode, mapId) || item == null || item.Mode != mode || item.MapId != mapId) return false;
            if (Selected == null) Selected = new Dictionary<string, string>(StringComparer.Ordinal);
            Selected[CombatProgressionRules.SelectedKey(mode, mapId)] = id;
            return true;
        }

        public bool SaveClass(CombatClass value, int playerLevel, out string error)
        {
            error = "Invalid combat class.";
            CombatClass item = null;
            try { if (value != null) item = CombatClass.FromPayload(value.ToPayload()); }
            catch (ArgumentException) { }
            if (item == null || item.Id.Length == 0) return false;
            if (item.PerkIds.Length > CombatProgressionRules.PerkSlots(playerLevel)) { error = "The second perk slot unlocks at player level 10."; return false; }
            foreach (string perk in item.PerkIds) if (playerLevel < CombatProgressionRules.PerkUnlockLevel(perk)) { error = "Perk is locked."; return false; }
            foreach (string dot in item.RedDotWeaponIds) if (!CombatProgressionRules.CanMountRedDot(dot) || CombatProgressionRules.WeaponLevel(GetWeaponXp(dot)) < CombatProgressionRules.RedDotUnlockLevel) { error = "Red dot is locked."; return false; }
            if (Classes == null) Classes = new List<CombatClass>();
            CombatClass existing = FindClass(item.Id, item.Mode, item.MapId);
            int count = 0;
            foreach (CombatClass entry in Classes) if (entry != null && entry.Mode == item.Mode && entry.MapId == item.MapId) count++;
            if (existing == null && count >= CombatProgressionRules.MaxClassesPerContext) { error = "Five classes per mode and map are allowed."; return false; }
            if (existing == null) Classes.Add(item);
            else Classes[Classes.IndexOf(existing)] = item;
            error = "";
            return true;
        }
    }

    internal static class CombatProgressionRules
    {
        public const int RedDotUnlockLevel = 3;
        public const int MaxClassesPerContext = 5;
        public const int SecondPerkSlotUnlockLevel = 10;
        public const int MaxXp = 1000000000;

        public static bool ValidClassId(string id) { return id != null && id.Length == 1 && id[0] >= '1' && id[0] <= '5'; }

        public static bool IsWeaponId(string id)
        {
            switch (id)
            {
                case "bunker_pistol": case "bunker_shotgun": case "bunker_smg": case "bunker_rifle": case "bunker_ak47": case Beacon70.Id:
                case "ww2_webley_mk_vi": case "ww2_sten_mk_ii": case "ww2_captured_mp40": case "ww2_lee_enfield_no4":
                case "ww2_captured_kar98k": case "ww2_thompson_m1a1": return true;
                default: return MultiplayerArmory.Find(id) != null;
            }
        }

        public static bool IsSidearm(string id) { return MultiplayerArmory.PoseId(id) == "bunker_pistol" || id == "ww2_webley_mk_vi"; }
        public static bool CanMountRedDot(string id)
        {
            var addition = MultiplayerArmory.Find(id);
            if (addition != null) return addition.Pose != 3;
            return IsWeaponId(id) && id != Beacon70.Id && id != "ww2_lee_enfield_no4" && id != "ww2_captured_kar98k";
        }
        public static bool IsMapWeapon(string id, string mapId)
        {
            return IsWeaponId(id) && ((mapId == "bunker" && id.StartsWith("bunker_", StringComparison.Ordinal)) ||
                (mapId == "colditz" && id.StartsWith("ww2_", StringComparison.Ordinal)));
        }

        public static int WeaponLevel(int xp) { return Level(xp, 100, 20); }
        public static int PerkLevel(int xp) { return Level(xp, 150, 10); }
        public static int WeaponXpForLevel(int level) { return Threshold(level, 100, 20); }
        public static int PerkXpForLevel(int level) { return Threshold(level, 150, 10); }
        public static double WeaponDamageMultiplier(int xp) { return 1.0 + 0.01 * (WeaponLevel(xp) - 1); }
        public static int PerkSlots(int playerLevel) { return playerLevel >= SecondPerkSlotUnlockLevel ? 2 : 1; }

        public static int PerkUnlockLevel(string id)
        {
            switch (id)
            {
                case "quick_hands": return 1;
                case "steady_aim": return 5;
                case "endurance": return 12;
                case "blast_shield": return 20;
                default: return 0;
            }
        }

        // Fractions are reductions; apply their complement to the affected statistic.
        public static double PerkReduction(string id, int xp)
        {
            int level = PerkLevel(xp);
            if (id == "quick_hands" || id == "steady_aim") return 0.08 + 0.01 * (level - 1);
            if (id == "endurance" || id == "blast_shield") return 0.10 + 0.015 * (level - 1);
            return 0;
        }

        public static bool ValidContext(string mode, string mapId)
        {
            return ((mode == "horde_survival" || mode == "deathmatch") && (mapId == "bunker" || mapId == "colditz"))
                || (mode == "deathmatch" && LiteArenaPack.IsAdded(mapId));
        }

        public static string SelectedKey(string mode, string mapId) { return ValidContext(mode, mapId) ? mode + ":" + mapId : ""; }

        public static bool SafeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 80 || id[0] == '_' || id[0] == '-' || Reserved(id)) return false;
            foreach (char c in id) if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '_' && c != '-') return false;
            return true;
        }

        internal static bool SafeObject(IDictionary<string, object> data)
        {
            foreach (string key in data.Keys) if (Reserved(key)) return false;
            return true;
        }

        private static bool Reserved(string key)
        {
            return string.Equals(key, "__proto__", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "prototype", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "constructor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "__type", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool StringField(IDictionary<string, object> data, string key, out string value)
        {
            object raw;
            value = data.TryGetValue(key, out raw) ? raw as string : null;
            return value != null;
        }

        public static int SafeXp(IDictionary<string, int> values, string id)
        {
            int xp;
            return values != null && SafeId(id) && values.TryGetValue(id, out xp) ? Math.Max(0, Math.Min(MaxXp, xp)) : 0;
        }

        public static void AddXp(IDictionary<string, int> values, string id, int gain)
        {
            if (values == null || !SafeId(id) || gain <= 0) return;
            if (!values.ContainsKey(id) && values.Count >= 256) return;
            values[id] = (int)Math.Min(MaxXp, (long)SafeXp(values, id) + gain);
        }

        internal static Dictionary<string, int> ReadXpMap(object value, bool perks)
        {
            Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.Ordinal);
            IDictionary<string, object> data = value as IDictionary<string, object>;
            if (data == null) return result;
            foreach (KeyValuePair<string, object> pair in data)
            {
                if (!SafeId(pair.Key) || (perks ? PerkUnlockLevel(pair.Key) == 0 : !IsWeaponId(pair.Key))) continue;
                int xp;
                if (TryXp(pair.Value, out xp)) result[pair.Key] = xp;
                if (result.Count >= 256) break;
            }
            return result;
        }

        internal static Dictionary<string, object> XpPayload(IDictionary<string, int> values, bool perks)
        {
            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
            if (values == null) return result;
            List<string> keys = new List<string>(values.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                if (!SafeId(key) || (perks ? PerkUnlockLevel(key) == 0 : !IsWeaponId(key))) continue;
                result[key] = Math.Max(0, Math.Min(MaxXp, values[key]));
                if (result.Count >= 256) break;
            }
            return result;
        }

        internal static bool TryXp(object raw, out int xp)
        {
            xp = 0;
            if (!(raw is int) && !(raw is long) && !(raw is double) && !(raw is decimal) && !(raw is float) && !(raw is short)) return false;
            double number = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (double.IsNaN(number) || double.IsInfinity(number) || number != Math.Floor(number)) return false;
            xp = number >= MaxXp ? MaxXp : number <= 0 ? 0 : (int)number;
            return true;
        }

        private static int Level(int xp, int scale, int cap)
        {
            int result = 1;
            while (result < cap && Math.Max(0, xp) >= Threshold(result + 1, scale, cap)) result++;
            return result;
        }

        private static int Threshold(int level, int scale, int cap)
        {
            long bounded = Math.Max(1, Math.Min(cap, level));
            return (int)(scale * bounded * (bounded - 1) / 2);
        }
    }

    internal sealed partial class Profile
    {
        public CombatProgression CombatProgress = new CombatProgression();
        public CombatProgression OfflineCombatProgress = new CombatProgression();
        private Dictionary<string, CombatProgression> onlineCombatProgress = new Dictionary<string, CombatProgression>(StringComparer.Ordinal);
        private string activeCombatProgressKey = "";
        private const int CombatProgressCacheLimit = 32;
        private long nextCombatProgressRequestOrder;
        private long lastCombatProgressRequestOrder;
        private readonly object combatProgressOrderLock = new object();

        internal long NextCombatProgressRequestOrder() { return System.Threading.Interlocked.Increment(ref nextCombatProgressRequestOrder); }

        internal bool AcceptCombatProgressResponseOrder(long order)
        {
            lock (combatProgressOrderLock)
            {
                if (order < lastCombatProgressRequestOrder) return false;
                lastCombatProgressRequestOrder = order;
                return true;
            }
        }

        internal string CombatProgressContextKey { get { return CombatCacheKey(ServerUrl, UserId, ServerCode); } }
        internal string CombatProgressIdentityKey
        {
            get
            {
                string identity = CombatSerializer().Serialize(new string[] { CombatProgressContextKey, ProfileId, Token });
                using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
                    return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity)));
            }
        }

        public CombatProgression GetOnlineCombatProgress()
        {
            string key = CombatProgressContextKey;
            if (key != activeCombatProgressKey)
            {
                CacheActiveCombatProgress();
                activeCombatProgressKey = key;
                CombatProgression cached;
                CombatProgress = key.Length != 0 && onlineCombatProgress.TryGetValue(key, out cached) ? cached.DeepClone() : new CombatProgression();
            }
            if (CombatProgress == null || object.ReferenceEquals(CombatProgress, OfflineCombatProgress)) CombatProgress = new CombatProgression();
            return CombatProgress;
        }

        public CombatProgression GetCombatProgress(bool offline)
        {
            if (!offline) return GetOnlineCombatProgress();
            if (OfflineCombatProgress == null) OfflineCombatProgress = new CombatProgression();
            return OfflineCombatProgress;
        }

        public CombatProgression CombatProgressFor(bool offline) { return GetCombatProgress(offline); }

        internal void SetOnlineCombatProgress(CombatProgression value)
        {
            GetOnlineCombatProgress();
            if (activeCombatProgressKey.Length == 0) return;
            CombatProgress = value == null ? new CombatProgression() : value.DeepClone();
            CacheActiveCombatProgress();
        }

        public void LoadCombatProgress(string json)
        {
            CombatProgress = new CombatProgression();
            OfflineCombatProgress = new CombatProgression();
            onlineCombatProgress.Clear();
            activeCombatProgressKey = "";
            if (string.IsNullOrWhiteSpace(json) || json.Length > 524288) return;
            try
            {
                IDictionary<string, object> root = CombatSerializer().DeserializeObject(json) as IDictionary<string, object>;
                if (root == null || !CombatProgressionRules.SafeObject(root)) return;
                object raw;
                if (!root.TryGetValue("version", out raw) || !(raw is int) || (int)raw != 1) return;
                if (root.TryGetValue("offline", out raw)) OfflineCombatProgress = CombatProgression.FromPayload(raw);
                IDictionary<string, object> online = root.TryGetValue("online", out raw) ? raw as IDictionary<string, object> : null;
                if (online != null) foreach (KeyValuePair<string, object> pair in online)
                {
                    if (ValidCombatCacheKey(pair.Key) && CombatProgression.IsPayload(pair.Value)) onlineCombatProgress[pair.Key] = CombatProgression.FromPayload(pair.Value);
                    if (onlineCombatProgress.Count >= CombatProgressCacheLimit) break;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            // Identity fields may appear later in the profile file; activation remains lazy.
        }

        public string SaveCombatProgress()
        {
            GetOnlineCombatProgress();
            CacheActiveCombatProgress();
            Dictionary<string, object> online = new Dictionary<string, object>(StringComparer.Ordinal);
            List<string> keys = new List<string>(onlineCombatProgress.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys) online[key] = onlineCombatProgress[key].ToPayload();
            return CombatSerializer().Serialize(new Dictionary<string, object> {
                { "version", 1 }, { "offline", GetCombatProgress(true).ToPayload() }, { "online", online }
            });
        }

        public void CopyCombatProgressFrom(Profile other)
        {
            if (other == null || object.ReferenceEquals(this, other)) return;
            other.CacheActiveCombatProgress();
            OfflineCombatProgress = other.OfflineCombatProgress == null ? new CombatProgression() : other.OfflineCombatProgress.DeepClone();
            onlineCombatProgress = new Dictionary<string, CombatProgression>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, CombatProgression> pair in other.onlineCombatProgress) onlineCombatProgress[pair.Key] = pair.Value.DeepClone();
            activeCombatProgressKey = "";
            CombatProgress = new CombatProgression();
            GetOnlineCombatProgress();
        }

        private void CacheActiveCombatProgress()
        {
            if (activeCombatProgressKey.Length == 0 || CombatProgress == null || object.ReferenceEquals(CombatProgress, OfflineCombatProgress)) return;
            if (!onlineCombatProgress.ContainsKey(activeCombatProgressKey) && onlineCombatProgress.Count >= CombatProgressCacheLimit)
            {
                List<string> keys = new List<string>(onlineCombatProgress.Keys);
                keys.Sort(StringComparer.Ordinal);
                onlineCombatProgress.Remove(keys[0]);
            }
            onlineCombatProgress[activeCombatProgressKey] = CombatProgress.DeepClone();
        }

        private static JavaScriptSerializer CombatSerializer() { return new JavaScriptSerializer { MaxJsonLength = 524288, RecursionLimit = 32 }; }

        private static string CombatCacheKey(string url, string user, string code)
        {
            if (string.IsNullOrWhiteSpace(user) || user.Length > 128 || (code != null && code.Length > 32) || string.IsNullOrWhiteSpace(url) || url.Length > 2048) return "";
            foreach (char c in user) if (char.IsControl(c)) return "";
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return "";
            string normalizedCode = NormalizeServerCode(code);
            if (normalizedCode.Length == 0 && (GameForm.CombatProgressRequiresServerCode || !string.IsNullOrWhiteSpace(code))) return "";
            return CombatSerializer().Serialize(new string[] { uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/'), user, normalizedCode });
        }

        private static bool ValidCombatCacheKey(string key)
        {
            if (key == null || key.Length > 4096) return false;
            try
            {
                IList fields = CombatSerializer().DeserializeObject(key) as IList;
                return fields != null && fields.Count == 3 && fields[0] is string && fields[1] is string && fields[2] is string &&
                    key == CombatCacheKey((string)fields[0], (string)fields[1], (string)fields[2]);
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }
    }

    internal sealed partial class NativeServerClient
    {
        private long lastCombatProgressResponseOrder;
        private string lastCombatProgressResponseKey = "";

        public NativeServerResult FetchCombatProgression()
        {
            return PostCombatProgress("/api/native/combat-progression", new Dictionary<string, object>());
        }

        public NativeServerResult SaveCombatClass(CombatClass value)
        {
            if (value == null) return ResultFromResponse(Error("Invalid combat class."));
            try { return PostCombatProgress("/api/native/combat-class", new Dictionary<string, object> { { "class", value.ToPayload() } }); }
            catch (ArgumentException) { return ResultFromResponse(Error("Invalid combat class.")); }
        }

        public NativeServerResult SelectCombatClass(string id, string mode, string mapId)
        {
            if (!CombatProgressionRules.ValidClassId(id) || !CombatProgressionRules.ValidContext(mode, mapId)) return ResultFromResponse(Error("Invalid combat class selection."));
            return PostCombatProgress("/api/native/combat-class", new Dictionary<string, object> { { "selectClassId", id }, { "mode", mode }, { "mapId", mapId } });
        }

        private NativeServerResult PostCombatProgress(string path, Dictionary<string, object> fields)
        {
            lock (requestLock)
            {
                string key = profile.CombatProgressContextKey;
                string identity = profile.CombatProgressIdentityKey;
                string url = profile.ServerUrl;
                if (smpWorkerIdentity != null || key.Length == 0 || string.IsNullOrWhiteSpace(profile.Token)) return ResultFromResponse(Error("Sign in to a server to use online combat progression."));
                Dictionary<string, object> payload = IdentityPayload();
                foreach (KeyValuePair<string, object> field in fields) payload[field.Key] = field.Value;
                if (profile.CombatProgressContextKey != key || profile.CombatProgressIdentityKey != identity) return ResultFromResponse(Error("Server or profile changed before the combat progression request."));
                long combatOrder = profile.NextCombatProgressRequestOrder();
                // Post reads ServerUrl from its owner; use a detached transport owner, never a live UI profile.
                NativeServerClient transport = new NativeServerClient(new Profile { ServerUrl = url });
                Dictionary<string, object> response = transport.Post(path, payload);
                if (profile.CombatProgressContextKey != key || profile.CombatProgressIdentityKey != identity) return ResultFromResponse(Error("Server or profile changed during the combat progression request."));
                response["_clientCombatProgressKey"] = key;
                response["_clientCombatProgressIdentity"] = identity;
                response["_clientCombatProgressOrder"] = combatOrder;
                NativeServerResult result = ResultFromResponse(response);
                result.ProfileResponse = response;
                return result;
            }
        }

        // The parent calls this from login/profile/finish response hooks; it reports whether a save is needed.
        public bool ApplyCombatProgressResponse(Dictionary<string, object> response)
        {
            lock (requestLock)
            {
                if (smpWorkerIdentity != null || response == null || !BoolValue(response, "ok")) return false;
                object raw;
                if (!response.TryGetValue("combatProgression", out raw) || !CombatProgression.IsPayload(raw)) return false;
                string key = profile.CombatProgressContextKey;
                if (key.Length == 0) return false;
                object expected;
                if (response.TryGetValue("_clientCombatProgressKey", out expected) && !string.Equals(expected as string, key, StringComparison.Ordinal)) return false;
                if (response.TryGetValue("_clientCombatProgressIdentity", out expected) && !string.Equals(expected as string, profile.CombatProgressIdentityKey, StringComparison.Ordinal)) return false;
                object serverCode;
                if (response.TryGetValue("serverCode", out serverCode) && (!(serverCode is string) || Profile.NormalizeServerCode((string)serverCode) != Profile.NormalizeServerCode(profile.ServerCode))) return false;
                Dictionary<string, object> serverProfile = ObjectValue(response, "profile");
                object user;
                if (serverProfile != null && serverProfile.TryGetValue("id", out user) && !string.Equals(user as string, profile.UserId, StringComparison.Ordinal)) return false;
                long order = 0;
                object orderValue;
                if (!response.ContainsKey("_clientCombatProgressOrder") && response.TryGetValue("_clientProfileResponseOrder", out orderValue))
                {
                    if (!(orderValue is long) && !(orderValue is int)) return false;
                    order = Convert.ToInt64(orderValue, System.Globalization.CultureInfo.InvariantCulture);
                    if (order < 0 || (lastCombatProgressResponseKey == key && order < lastCombatProgressResponseOrder)) return false;
                }
                CombatProgression parsed = CombatProgression.FromPayload(raw);
                if (response.TryGetValue("_clientCombatProgressOrder", out orderValue))
                {
                    if (!(orderValue is long) && !(orderValue is int)) return false;
                    long combatOrder = Convert.ToInt64(orderValue, System.Globalization.CultureInfo.InvariantCulture);
                    if (combatOrder <= 0 || !profile.AcceptCombatProgressResponseOrder(combatOrder)) return false;
                }
                JavaScriptSerializer json = new JavaScriptSerializer();
                bool changed = json.Serialize(profile.GetOnlineCombatProgress().ToPayload()) != json.Serialize(parsed.ToPayload());
                profile.SetOnlineCombatProgress(parsed);
                if (lastCombatProgressResponseKey != key) lastCombatProgressResponseOrder = 0;
                lastCombatProgressResponseKey = key;
                if (order > 0) lastCombatProgressResponseOrder = order;
                return changed;
            }
        }
    }

    internal sealed partial class GameForm
    {
        internal static bool CombatProgressRequiresServerCode { get { return ClientEdition == "local"; } }
    }
}
