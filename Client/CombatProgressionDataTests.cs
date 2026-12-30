using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class CombatProgressionDataTests
    {
        internal static void Run()
        {
            TestRules();
            TestStrictClasses();
            TestProgressionAndClone();
            TestXpMaps();
            TestProfileIsolation();
            TestResponseSafety();
            TestTransport();
            Console.WriteLine("Combat progression rules/strict JSON/clone/cache isolation/stale responses/transport PASS");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Combat progression: " + message);
        }

        private static void Near(double actual, double expected, string message) { Check(Math.Abs(actual - expected) < 0.000000001, message); }

        private static CombatClass Class(string id, string mode = "deathmatch", string map = "bunker")
        {
            return new CombatClass { Id = id, Name = "Class " + id, Mode = mode, MapId = map,
                PrimaryId = map == "colditz" ? "ww2_sten_mk_ii" : "bunker_shotgun",
                SidearmId = map == "colditz" ? "ww2_webley_mk_vi" : "bunker_pistol",
                PerkIds = new[] { "quick_hands" }, RedDotWeaponIds = new string[0] };
        }

        private static CombatProgression Progress(int xp)
        {
            CombatProgression result = new CombatProgression();
            result.WeaponXp["bunker_shotgun"] = xp;
            result.PerkXp["quick_hands"] = 150;
            result.Classes.Add(Class("1"));
            result.Selected["deathmatch:bunker"] = "1";
            return result;
        }

        private static Profile Owner(string url = "http://127.0.0.1:1")
        {
            return new Profile { ProfileId = "combat-fixture", UserId = "combat-user", Username = "CombatFixture",
                Token = "isolated-fixture-token", ServerUrl = url, ServerCode = "COMBAT-A" };
        }

        private static Dictionary<string, object> Response(int xp, long order = 0)
        {
            Dictionary<string, object> result = new Dictionary<string, object> { { "ok", true }, { "combatProgression", Progress(xp).ToPayload() } };
            if (order > 0) result["_clientProfileResponseOrder"] = order;
            return result;
        }

        private static void TestRules()
        {
            for (int level = 1; level <= 20; level++)
            {
                int threshold = 100 * level * (level - 1) / 2;
                Check(CombatProgressionRules.WeaponXpForLevel(level) == threshold, "weapon threshold " + level);
                Check(CombatProgressionRules.WeaponLevel(threshold) == level, "weapon threshold boundary " + level);
                if (level > 1) Check(CombatProgressionRules.WeaponLevel(threshold - 1) == level - 1, "weapon pre-boundary " + level);
                Near(CombatProgressionRules.WeaponDamageMultiplier(threshold), 1 + 0.01 * (level - 1), "weapon damage " + level);
            }
            for (int level = 1; level <= 10; level++)
            {
                int threshold = 150 * level * (level - 1) / 2;
                Check(CombatProgressionRules.PerkXpForLevel(level) == threshold, "perk threshold " + level);
                Check(CombatProgressionRules.PerkLevel(threshold) == level, "perk boundary " + level);
                if (level > 1) Check(CombatProgressionRules.PerkLevel(threshold - 1) == level - 1, "perk pre-boundary " + level);
                foreach (string id in new[] { "quick_hands", "steady_aim" }) Near(CombatProgressionRules.PerkReduction(id, threshold), .08 + .01 * (level - 1), "reload/spread scaling");
                foreach (string id in new[] { "endurance", "blast_shield" }) Near(CombatProgressionRules.PerkReduction(id, threshold), .10 + .015 * (level - 1), "sprint/blast scaling");
            }
            Check(CombatProgressionRules.WeaponLevel(int.MinValue) == 1 && CombatProgressionRules.WeaponLevel(int.MaxValue) == 20, "weapon clamps");
            Check(CombatProgressionRules.PerkLevel(-1) == 1 && CombatProgressionRules.PerkLevel(int.MaxValue) == 10, "perk clamps");
            Check(CombatProgressionRules.WeaponXpForLevel(int.MaxValue) == 19000 && CombatProgressionRules.PerkXpForLevel(int.MinValue) == 0, "threshold clamps");
            Check(CombatProgressionRules.PerkUnlockLevel("quick_hands") == 1 && CombatProgressionRules.PerkUnlockLevel("steady_aim") == 5 &&
                CombatProgressionRules.PerkUnlockLevel("endurance") == 12 && CombatProgressionRules.PerkUnlockLevel("blast_shield") == 20, "perk unlocks");
            Check(CombatProgressionRules.PerkSlots(9) == 1 && CombatProgressionRules.PerkSlots(10) == 2 && CombatProgressionRules.RedDotUnlockLevel == 3, "slot/sight unlocks");
            Check(CombatProgressionRules.PerkUnlockLevel("constructor") == 0 && CombatProgressionRules.PerkReduction("unknown", 1000) == 0, "unknown perk");
            Check(CombatProgressionRules.SelectedKey("deathmatch", "colditz") == "deathmatch:colditz" && CombatProgressionRules.SelectedKey("invalid", "bunker") == "", "strict selection scope");
        }

        private static void TestStrictClasses()
        {
            JavaScriptSerializer json = new JavaScriptSerializer();
            CombatClass original = Class("1");
            CombatClass parsed = CombatClass.FromPayload(json.DeserializeObject(json.Serialize(original.ToPayload())));
            Check(parsed != null && parsed.Id == "1" && parsed.PerkIds[0] == "quick_hands", "class JSON round trip");
            string[] keys = { "id", "name", "mode", "mapId", "primaryId", "sidearmId", "perkIds", "redDotWeaponIds" };
            foreach (string key in keys)
            {
                Dictionary<string, object> malformed = original.ToPayload(); malformed.Remove(key);
                Check(CombatClass.FromPayload(malformed) == null, "missing " + key);
                malformed = original.ToPayload(); malformed[key] = 1;
                Check(CombatClass.FromPayload(malformed) == null, "wrong type " + key);
            }
            foreach (string key in new[] { "__proto__", "constructor", "prototype", "extra" })
            {
                Dictionary<string, object> bad = original.ToPayload(); bad[key] = new Dictionary<string, object>();
                Check(CombatClass.FromPayload(bad) == null, "unexpected class key " + key);
            }
            foreach (string id in new[] { "", "0", "6", "01", "__proto__", "constructor", "1\n" })
            {
                Dictionary<string, object> bad = original.ToPayload(); bad["id"] = id;
                Check(CombatClass.FromPayload(bad) == null, "invalid slot " + id);
            }
            Dictionary<string, object> values = original.ToPayload(); values["perkIds"] = "quick_hands";
            Check(CombatClass.FromPayload(values) == null, "scalar perk list");
            values["perkIds"] = new[] { "quick_hands", "quick_hands" };
            Check(CombatClass.FromPayload(values) == null, "duplicate perks");
            values["perkIds"] = new[] { "constructor" };
            Check(CombatClass.FromPayload(values) == null, "unknown perk");
            values = original.ToPayload(); values["redDotWeaponIds"] = new[] { "bunker_smg" };
            Check(CombatClass.FromPayload(values) == null, "unequipped red dot");
            values = original.ToPayload(); values["name"] = "Class\n1";
            Check(CombatClass.FromPayload(values) == null, "control name");
            values["name"] = new string('x', 33);
            Check(CombatClass.FromPayload(values) == null, "oversized name");
            values = original.ToPayload(); values["primaryId"] = "bunker_pistol";
            Check(CombatClass.FromPayload(values) == null, "pistol primary");
            values = Class("1", "horde_survival").ToPayload(); values["sidearmId"] = "ww2_webley_mk_vi";
            Check(CombatClass.FromPayload(values) == null, "cross-map zombie class");
            CombatClass clone = original.DeepClone(); clone.PerkIds[0] = "steady_aim";
            Check(original.PerkIds[0] == "quick_hands", "class array clone");
            Dictionary<string, object> payload = original.ToPayload(); ((string[])payload["perkIds"])[0] = "steady_aim";
            Check(original.PerkIds[0] == "quick_hands", "class payload aliases source");
        }

        private static void TestProgressionAndClone()
        {
            CombatProgression source = Progress(300);
            source.Classes.Clear(); source.Selected.Clear();
            foreach (string mode in new[] { "deathmatch", "horde_survival" })
            foreach (string map in new[] { "bunker", "colditz" })
            {
                for (int slot = 1; slot <= 5; slot++) source.Classes.Add(Class(slot.ToString(CultureInfo.InvariantCulture), mode, map));
                source.Selected[mode + ":" + map] = "1";
            }
            CombatProgression parsed = CombatProgression.FromPayload(source.ToPayload());
            Check(parsed.Classes.Count == 20 && parsed.Selected.Count == 4, "slots must be independent per context");
            Check(parsed.SelectedClass("horde_survival", "colditz").SidearmId == "ww2_webley_mk_vi", "scoped selection");
            source.Classes.Add(Class("1"));
            Check(CombatProgression.FromPayload(source.ToPayload()).Classes.Count == 20, "duplicate slots accepted");
            CombatProgression clone = source.DeepClone();
            clone.WeaponXp["bunker_shotgun"] = 999; clone.PerkXp["quick_hands"] = 999;
            clone.Classes[0].PerkIds[0] = "steady_aim"; clone.Classes.RemoveAt(1); clone.Selected["deathmatch:bunker"] = "2";
            Check(source.GetWeaponXp("bunker_shotgun") == 300 && source.GetPerkXp("quick_hands") == 150 && source.Classes[0].PerkIds[0] == "quick_hands" && source.Selected["deathmatch:bunker"] == "1" && source.Classes.Count == 21, "progression clone aliases source");
            Check(!parsed.SelectClass("1", "invalid", "bunker") && !parsed.SelectClass("6", "deathmatch", "bunker"), "invalid selection accepted");
            CombatProgression single = Progress(0);
            string error;
            CombatClass edited = Class("1"); edited.PerkIds = new[] { "quick_hands", "steady_aim" };
            Check(!single.SaveClass(edited, 9, out error) && single.SaveClass(edited, 10, out error), "second slot gating");
            edited.PerkIds = new[] { "endurance" };
            Check(!single.SaveClass(edited, 11, out error) && single.SaveClass(edited, 12, out error), "perk player unlock gating");
            edited.PerkIds = new[] { "blast_shield" };
            Check(!single.SaveClass(edited, 19, out error) && single.SaveClass(edited, 20, out error), "blast player unlock gating");
            edited.RedDotWeaponIds = new[] { "bunker_shotgun" };
            Check(!single.SaveClass(edited, 20, out error), "locked red dot accepted");
            single.WeaponXp["bunker_shotgun"] = 300;
            Check(single.SaveClass(edited, 20, out error), "unlocked red dot rejected");
            Dictionary<string, object> raw = single.ToPayload(); raw["selected"] = new Dictionary<string, object> { { "horde_survival:bunker", "1" }, { "__proto__", "1" } };
            Check(CombatProgression.FromPayload(raw).Selected.Count == 0, "poisoned or cross-scope selection");
        }

        private static void TestXpMaps()
        {
            Dictionary<string, object> raw = Progress(0).ToPayload();
            raw["weaponXp"] = new Dictionary<string, object> { { "bunker_shotgun", long.MaxValue }, { "bunker_pistol", -10 },
                { "bunker_smg", "900" }, { "bunker_rifle", true }, { "bunker_ak47", 1.5 }, { "ww2_sten_mk_ii", double.NaN },
                { "ww2_captured_mp40", double.PositiveInfinity }, { "ww2_webley_mk_vi", new object[0] },
                { "unknown_weapon", 50 }, { "__proto__", 100 }, { "constructor", 100 }, { "prototype", 100 } };
            raw["perkXp"] = new Dictionary<string, object> { { "quick_hands", 150 }, { "unknown_perk", 100 }, { "constructor", 100 } };
            CombatProgression parsed = CombatProgression.FromPayload(raw);
            Check(parsed.WeaponXp.Count == 2 && parsed.GetWeaponXp("bunker_shotgun") == CombatProgressionRules.MaxXp && parsed.GetWeaponXp("bunker_pistol") == 0, "unsafe XP maps");
            Check(parsed.PerkXp.Count == 1 && parsed.GetPerkXp("quick_hands") == 150, "unsafe perk maps");
            parsed.AddWeaponXp("bunker_shotgun", int.MaxValue); parsed.AddPerkXp("quick_hands", int.MaxValue);
            parsed.AddWeaponXp("constructor", 100); parsed.AddPerkXp("bogus", 100);
            Check(parsed.GetWeaponXp("bunker_shotgun") == CombatProgressionRules.MaxXp && parsed.GetPerkXp("quick_hands") == CombatProgressionRules.MaxXp && parsed.WeaponXp.Count == 2 && parsed.PerkXp.Count == 1, "saturating XP additions");
            parsed.AddWeaponXp("bunker_shotgun", -500);
            Check(parsed.GetWeaponXp("bunker_shotgun") == CombatProgressionRules.MaxXp, "negative XP addition");
        }

        private static void TestProfileIsolation()
        {
            Profile source = Owner();
            source.OfflineCombatProgress = Progress(900);
            source.SetOnlineCombatProgress(Progress(100));
            source.ServerUrl = "http://127.0.0.1:2";
            Check(source.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0, "URL cache isolation");
            source.SetOnlineCombatProgress(Progress(200));
            source.UserId = "other-user";
            Check(source.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0, "user cache isolation");
            source.SetOnlineCombatProgress(Progress(300));
            source.ServerCode = "COMBAT-B";
            Check(source.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0, "server code cache isolation");
            source.SetOnlineCombatProgress(Progress(400));
            string saved = source.SaveCombatProgress();
            Check(!saved.Contains(source.Token) && !saved.Contains("isolated-fixture"), "credentials in cache JSON");
            Profile loaded = new Profile(); loaded.LoadCombatProgress(saved);
            loaded.ServerUrl = "http://127.0.0.1:1"; loaded.UserId = "combat-user"; loaded.ServerCode = "COMBAT-A";
            Check(loaded.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 100 && loaded.CombatProgressFor(true).GetWeaponXp("bunker_shotgun") == 900, "load-before-identity or offline isolation");
            loaded.ServerUrl = "http://127.0.0.1:2";
            Check(loaded.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 200, "second server restore");
            loaded.UserId = "other-user"; loaded.ServerCode = "COMBAT-B";
            Check(loaded.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 400, "second identity restore");
            Profile copied = Owner("http://127.0.0.1:2"); copied.UserId = "other-user"; copied.ServerCode = "COMBAT-B";
            copied.CopyCombatProgressFrom(source); copied.CombatProgressFor(false).WeaponXp["bunker_shotgun"] = 1; copied.OfflineCombatProgress.Classes[0].PerkIds[0] = "steady_aim";
            Check(source.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 400 && source.OfflineCombatProgress.Classes[0].PerkIds[0] == "quick_hands", "profile copy aliases source");
            Profile unbound = Owner(); unbound.OfflineCombatProgress = Progress(888); unbound.CombatProgress = unbound.OfflineCombatProgress;
            unbound.LoadCombatProgress(unbound.SaveCombatProgress());
            Check(unbound.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0 && unbound.CombatProgressFor(true).GetWeaponXp("bunker_shotgun") == 888, "offline alias leaked online");
            foreach (string invalid in new[] { "null", "[]", "{bad", "{\"version\":2}", new JavaScriptSerializer().Serialize(Progress(777).ToPayload()) })
            {
                loaded.LoadCombatProgress(invalid);
                Check(loaded.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0, "unbound/malformed JSON adopted online");
            }
        }

        private static void TestResponseSafety()
        {
            Profile owner = Owner(); NativeServerClient client = new NativeServerClient(owner);
            Check(client.ApplyCombatProgressResponse(Response(300, 3)), "valid response not applied");
            Check(!client.ApplyCombatProgressResponse(Response(100, 1)) && owner.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 300, "stale response applied");
            Check(!client.ApplyCombatProgressResponse(Response(300, 3)), "duplicate response changed data");
            Dictionary<string, object> response = Response(400, 4); response["ok"] = false;
            Check(!client.ApplyCombatProgressResponse(response), "failed response applied");
            response = Response(400, 4); response["combatProgression"] = new object[0];
            Check(!client.ApplyCombatProgressResponse(response), "malformed response wiped data");
            response = Response(400, 4); response["serverCode"] = "OTHER";
            Check(!client.ApplyCombatProgressResponse(response), "foreign server response applied");
            response = Response(400, 4); response["profile"] = new Dictionary<string, object> { { "id", "other-user" } };
            Check(!client.ApplyCombatProgressResponse(response), "foreign profile response applied");
            response = Response(500); response["_clientCombatProgressIdentity"] = owner.CombatProgressIdentityKey; response["_clientCombatProgressKey"] = owner.CombatProgressContextKey; response["_clientCombatProgressOrder"] = 2L;
            Check(new NativeServerClient(owner).ApplyCombatProgressResponse(response), "shared request order accepted");
            response = Response(400); response["_clientCombatProgressIdentity"] = owner.CombatProgressIdentityKey; response["_clientCombatProgressKey"] = owner.CombatProgressContextKey; response["_clientCombatProgressOrder"] = 1L;
            Check(!new NativeServerClient(owner).ApplyCombatProgressResponse(response) && owner.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 500, "separate client instances reordered responses");
            response = Response(600); response["_clientCombatProgressIdentity"] = owner.CombatProgressIdentityKey;
            owner.Token = "replacement-fixture-token";
            Check(!client.ApplyCombatProgressResponse(response), "old authentication response applied");
        }

        private static void TestTransport()
        {
            string previous = Profile.TestDataDirectory;
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-combat-test-" + Guid.NewGuid().ToString("N"));
            Profile.TestDataDirectory = directory;
            try
            {
                using (TransportFixture fixture = new TransportFixture())
                {
                    Profile owner = Owner(fixture.Url); owner.OfflineCombatProgress = Progress(999);
                    NativeServerClient client = new NativeServerClient(owner);
                    NativeServerResult fetched = client.FetchCombatProgression();
                    Check(fetched.Ok && fetched.ProfileResponse != null && owner.CombatProgress.GetWeaponXp("bunker_shotgun") == 0, "fetch must defer mutation to UI");
                    Check(client.ApplyCombatProgressResponse(fetched.ProfileResponse), "deferred fetch application");
                    NativeServerResult saved = client.SaveCombatClass(Class("1"));
                    Check(saved.Ok && owner.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 100, "save mutated profile on worker");
                    Check(client.ApplyCombatProgressResponse(saved.ProfileResponse), "deferred save application");
                    NativeServerResult selected = client.SelectCombatClass("1", "deathmatch", "bunker");
                    Check(selected.Ok && client.ApplyCombatProgressResponse(selected.ProfileResponse), "deferred select application");
                    fixture.Complete();
                    Check(fixture.Paths[0] == "/api/native/combat-progression" && fixture.Paths[1] == "/api/native/combat-class" && fixture.Paths[2] == "/api/native/combat-class", "POST routes");
                    foreach (Dictionary<string, object> request in fixture.Bodies)
                    {
                        Check((string)request["userId"] == owner.UserId && (string)request["token"] == owner.Token && (string)request["serverCode"] == owner.ServerCode, "missing auth payload");
                        Check(!request.ContainsKey("weaponXp") && !request.ContainsKey("combatProgression") && !request.ContainsKey("offline"), "client XP uploaded");
                    }
                    Check(CombatClass.FromPayload(fixture.Bodies[1]["class"]) != null && (string)fixture.Bodies[2]["selectClassId"] == "1" && (string)fixture.Bodies[2]["mode"] == "deathmatch" && (string)fixture.Bodies[2]["mapId"] == "bunker", "save/select request shape");
                    Check(owner.OfflineCombatProgress.GetWeaponXp("bunker_shotgun") == 999 && !Directory.Exists(Path.Combine(directory, "profiles")), "transport saved profile or touched offline data");
                    owner.ProfileId = "changed-profile";
                    Check(!client.ApplyCombatProgressResponse(selected.ProfileResponse), "late UI callback crossed profile switch");
                    Check(!client.SaveCombatClass(null).Ok && !client.SelectCombatClass("6", "deathmatch", "bunker").Ok, "invalid request issued");
                }
                Check(!new NativeServerClient(new Profile()).FetchCombatProgression().Ok, "unauthenticated request issued");
                TestInFlightIdentityChange();
                TestServerCodePolicy();
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void TestInFlightIdentityChange()
        {
            using (ManualResetEvent received = new ManualResetEvent(false))
            using (ManualResetEvent release = new ManualResetEvent(false))
            using (TransportFixture fixture = new TransportFixture(1, delegate(int index) {
                received.Set(); Check(release.WaitOne(5000), "identity fixture was not released");
            }))
            {
                Profile owner = Owner(fixture.Url);
                owner.SetOnlineCombatProgress(Progress(50));
                NativeServerResult result = null; Exception failure = null;
                Thread request = new Thread(delegate() {
                    try { result = new NativeServerClient(owner).FetchCombatProgression(); }
                    catch (Exception ex) { failure = ex; }
                });
                request.IsBackground = true; request.Start();
                try
                {
                    Check(received.WaitOne(5000), "identity fixture did not receive request");
                    owner.ServerUrl = "http://127.0.0.1:1"; owner.UserId = "changed-user"; owner.Token = "changed-token";
                }
                finally { release.Set(); request.Join(6000); }
                Check(!request.IsAlive && failure == null && result != null && !result.Ok && result.ProfileResponse == null, "in-flight identity change was accepted");
                fixture.Complete();
                Check((string)fixture.Bodies[0]["userId"] == "combat-user" && (string)fixture.Bodies[0]["token"] == "isolated-fixture-token", "request auth was not frozen");
                Check(owner.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 0, "in-flight data crossed identities");
                owner.ServerUrl = fixture.Url; owner.UserId = "combat-user"; owner.Token = "isolated-fixture-token";
                Check(owner.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 50, "stale request changed original cache");
            }
        }

        private static void TestServerCodePolicy()
        {
            Profile owner = Owner(); owner.ServerCode = ""; owner.OfflineCombatProgress = Progress(999);
            if (GameForm.CombatProgressRequiresServerCode)
            {
                Check(owner.CombatProgressContextKey.Length == 0 && !new NativeServerClient(owner).ApplyCombatProgressResponse(Response(100)), "Local accepted a code-free online context");
                Check(!new NativeServerClient(owner).FetchCombatProgression().Ok, "Local issued a request without its server code");
                return;
            }
            Check(owner.CombatProgressContextKey.Length != 0, "Native requires a server code its API does not return");
            owner.SetOnlineCombatProgress(Progress(50));
            Profile restored = Owner(); restored.ServerCode = ""; restored.LoadCombatProgress(owner.SaveCombatProgress());
            Check(restored.CombatProgressFor(false).GetWeaponXp("bunker_shotgun") == 50 && restored.CombatProgressFor(true).GetWeaponXp("bunker_shotgun") == 999, "code-free Native cache persistence");
            using (TransportFixture fixture = new TransportFixture(1))
            {
                owner.ServerUrl = fixture.Url;
                NativeServerClient client = new NativeServerClient(owner);
                NativeServerResult result = client.FetchCombatProgression();
                Check(result.Ok && client.ApplyCombatProgressResponse(result.ProfileResponse), "authenticated code-free Native progression");
                fixture.Complete();
                Check((string)fixture.Bodies[0]["serverCode"] == "" && owner.CombatProgressFor(true).GetWeaponXp("bunker_shotgun") == 999, "Native code-free request leaked offline data");
            }
        }

        private sealed class TransportFixture : IDisposable
        {
            private readonly TcpListener listener;
            private readonly Thread worker;
            private readonly int expectedRequests;
            private readonly Action<int> afterRead;
            private Exception failure;
            internal readonly List<string> Paths = new List<string>();
            internal readonly List<Dictionary<string, object>> Bodies = new List<Dictionary<string, object>>();
            internal readonly string Url;

            internal TransportFixture(int expectedRequests = 3, Action<int> afterRead = null)
            {
                this.expectedRequests = expectedRequests; this.afterRead = afterRead;
                listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
                worker = new Thread(Serve); worker.IsBackground = true; worker.Start();
            }

            private void Serve()
            {
                try
                {
                    for (int index = 0; index < expectedRequests; index++)
                    using (TcpClient connection = listener.AcceptTcpClient())
                    using (NetworkStream stream = connection.GetStream())
                    {
                        stream.ReadTimeout = stream.WriteTimeout = 5000;
                        StreamReader reader = new StreamReader(stream, Encoding.UTF8);
                        string first = reader.ReadLine();
                        Check(first != null && first.StartsWith("POST ", StringComparison.Ordinal), "fixture expected POST");
                        Paths.Add(first.Split(' ')[1]);
                        int length = 0; string line; bool expectContinue = false;
                        while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                        {
                            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim(), CultureInfo.InvariantCulture);
                            if (line.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase) && line.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) expectContinue = true;
                        }
                        if (expectContinue) { byte[] interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); stream.Write(interim, 0, interim.Length); stream.Flush(); }
                        Check(length > 0 && length < 65536, "fixture request size");
                        char[] body = new char[length]; int read = 0;
                        while (read < length) { int count = reader.Read(body, read, length - read); if (count == 0) throw new EndOfStreamException(); read += count; }
                        JavaScriptSerializer json = new JavaScriptSerializer();
                        Bodies.Add((Dictionary<string, object>)json.DeserializeObject(new string(body)));
                        if (afterRead != null) afterRead(index);
                        byte[] response = Encoding.UTF8.GetBytes(json.Serialize(Response((index + 1) * 100)));
                        byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + response.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
                        stream.Write(header, 0, header.Length); stream.Write(response, 0, response.Length); stream.Flush();
                    }
                }
                catch (Exception ex) { failure = ex; }
            }

            internal void Complete()
            {
                Check(worker.Join(6000), "fixture did not finish");
                if (failure != null) throw new InvalidOperationException("Combat transport fixture failed.", failure);
                Check(Bodies.Count == expectedRequests, "fixture request count");
            }

            public void Dispose() { listener.Stop(); worker.Join(6000); }
        }
    }

    internal sealed partial class GameForm
    {
        internal static void RunCombatProgressionDataSelfTest() { CombatProgressionDataTests.Run(); }
    }
}
