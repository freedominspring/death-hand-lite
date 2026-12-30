using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class LiteSaveFile
    {
        public string Format { get; set; }
        public string ExportedUtc { get; set; }
        public List<LiteSavedProfile> Profiles { get; set; }
        public Dictionary<string, object> World { get; set; }
    }

    internal sealed class LiteSavedProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Data { get; set; }
        public string Pin { get; set; }
        public string[] Achievements { get; set; }
    }

    internal static class LiteSaveTransfer
    {
        private const string Format = "DeathHandLite.Windows.Save.1";
        private const int Limit = 64 * 1024 * 1024;
        private static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 64 }; }
        private static readonly HashSet<string> PrivateProfileFields = new HashSet<string>(new[] {
            "Token", "TokenProtected", "UserId", "ServerCode", "ServerUrl", "TrustedLanOrigin",
            "TokenServerOrigin", "ServerPrivacyOrigin", "RememberServerSession", "DisplayDevice"
        }, StringComparer.OrdinalIgnoreCase);

        [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr user, out IntPtr path);
        internal static string Downloads()
        {
            Guid id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path) != 0)
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            try { return Marshal.PtrToStringUni(path); } finally { Marshal.FreeCoTaskMem(path); }
        }

        internal static LiteSaveFile Snapshot()
        {
            var document = new LiteSaveFile { Format = Format, ExportedUtc = DateTime.UtcNow.ToString("o"),
                Profiles = new List<LiteSavedProfile>(), World = LocalJsonStore.ExportLiteState() };
            foreach (ProfileSummary p in Profile.ListSummaries())
            {
                string stem = Path.Combine(Profile.DataRoot, "profiles", p.Id);
                document.Profiles.Add(new LiteSavedProfile {
                    Id = p.Id, Name = p.Username, Data = CleanProfile(File.ReadAllText(stem + ".txt")),
                    Pin = File.Exists(stem + ".pin") ? File.ReadAllText(stem + ".pin") : null,
                    Achievements = LiteAchievements.Load(p.Id).ToArray()
                });
            }
            return document;
        }

        private static string CleanProfile(string text)
        {
            List<string> clean = new List<string>();
            using (var lines = new StringReader(text ?? ""))
            {
                string line;
                while ((line = lines.ReadLine()) != null)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && !PrivateProfileFields.Contains(line.Substring(0, eq).Trim())) clean.Add(line);
                }
            }
            return string.Join(Environment.NewLine, clean);
        }

        internal static void Write(string path, LiteSaveFile document)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(Serializer().Serialize(document));
            if (bytes.Length > Limit) throw new InvalidDataException("Save exceeds the current 64 MB transfer limit.");
            AtomicWrite(path, bytes);
        }

        internal static LiteSaveFile Read(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > Limit) throw new InvalidDataException("The save is missing or too large.");
            LiteSaveFile data = Serializer().Deserialize<LiteSaveFile>(File.ReadAllText(path, Encoding.UTF8));
            Validate(data);
            return data;
        }

        internal static void SelfTest()
        {
            string original = Profile.TestDataDirectory;
            string root = Path.Combine(Path.GetTempPath(), "lite-save-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Profile.TestDataDirectory = Path.Combine(root, "first");
                Profile first = Profile.CreateNew("Save Tester", "");
                first.TotalXp = 450;
                first.Token = "must-not-export";
                first.Save();
                string pin = LiteProfilePin.Encode("1286");
                File.WriteAllText(Path.Combine(Profile.DataRoot, "profiles", first.ProfileId + ".pin"), pin);
                LiteAchievements.Save(first.ProfileId, new[]{"first-bite"});
                Profile.CreateNew("Second Tester", "");
                string run = LocalJsonStore.StartRun(first, "bunker", "horde");
                LocalJsonStore.FinishRun(first, run, 62, 2, 3, 120, "", "bunker", "horde",
                    new Dictionary<string, object> { { "shotEvents", new[] { new Dictionary<string, object> {
                        { "shotId", 1 }, { "timestamp", "2026-12-08T12:00:00Z" }, { "ammoAfter", 5 } } } } });
                string path = Path.Combine(root, "all.dhlsave");
                Write(path, Snapshot());
                LiteSaveFile data = Read(path);
                if (data.Profiles.Count != 2 || File.ReadAllText(path).Contains("must-not-export"))
                    throw new InvalidOperationException("Invalid export or leaked profile token.");
                Profile.TestDataDirectory = Path.Combine(root, "second");
                Profile own = Profile.CreateNew("Already Here", "");
                Import(data, data.Profiles.Where(p => p.Name == first.Username), false);
                if (Profile.LoadById(own.ProfileId) == null || Profile.LoadById(first.ProfileId).TotalXp != 450
                    || !LiteAchievements.Load(first.ProfileId).Contains("first-bite")
                    || !LiteProfilePin.Matches(File.ReadAllText(Path.Combine(Profile.DataRoot, "profiles", first.ProfileId + ".pin")), "1286"))
                    throw new InvalidOperationException("Selected profile was not restored.");
                if (!Serializer().Serialize(LocalJsonStore.ExportLiteState()).Contains("2026-12-08T12:00:00Z"))
                    throw new InvalidOperationException("Shot timestamp was not restored.");
                bool rejected = false;
                try { Import(data, data.Profiles, false); } catch (InvalidOperationException) { rejected = true; }
                if (!rejected || Profile.ListSummaries().Count != 2) throw new InvalidOperationException("Conflict changed target profiles.");
                Import(data, data.Profiles, true);
                if (Profile.LoadById(own.ProfileId) != null || Profile.ListSummaries().Count != 2)
                    throw new InvalidOperationException("Full restore did not replace the test profiles.");
                string state = Path.Combine(Profile.DataRoot, "offline_json", "local_state.json");
                string good = File.ReadAllText(state);
                foreach (string damage in new string[] { null, "", "null", "{}", "[]", "{", "{\"users\":{},\"runs\":false}" })
                {
                    File.WriteAllText(state + ".bak", good);
                    if (damage == null) File.Delete(state); else File.WriteAllText(state, damage);
                    if (!Serializer().Serialize(LocalJsonStore.ExportLiteState()).Contains(run) ||
                        File.ReadAllText(state + ".bak") != good) throw new Exception("Backup recovery failure");
                    LocalJsonStore.StartRun(first, "bunker", "horde");
                    if (!File.ReadAllText(state).Contains(run) || !File.ReadAllText(state + ".bak").Contains(run))
                        throw new Exception("Lost recovered history after next save");
                }
                File.WriteAllText(state, "");
                File.WriteAllText(state + ".bak", "null");
                try { LocalJsonStore.StartRun(first, "bunker", "horde"); throw new Exception("Wrote damaged store"); }
                catch (InvalidDataException) { }
                if (File.ReadAllText(state) != "" || File.ReadAllText(state + ".bak") != "null") throw new Exception("Damaged state overwritten");
                Console.WriteLine("Lite recovery, fail-closed writes, round trip, PIN, timestamp, selective import and conflict refusal passed.");
            }
            finally { Profile.TestDataDirectory = original; }
        }

        private static void Validate(LiteSaveFile data)
        {
            if (data == null || data.Format != Format || data.Profiles == null || data.Profiles.Count == 0
                || data.Profiles.Count > 512 || data.World == null)
                throw new InvalidDataException("Select a Death Hand Lite Windows save.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LiteSavedProfile p in data.Profiles)
            {
                if (p == null || string.IsNullOrEmpty(p.Id) || p.Id.Length > 64 || p.Id.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-')
                    || string.IsNullOrWhiteSpace(p.Name) || p.Name != Profile.CleanUsername(p.Name) || !ids.Add(p.Id) || !names.Add(p.Name)
                    || string.IsNullOrEmpty(p.Data) || p.Data.Length > 2 * 1024 * 1024
                    || p.Pin != null && !System.Text.RegularExpressions.Regex.IsMatch(p.Pin, @"^[A-Za-z0-9+/]{22}==:[A-Za-z0-9+/]{43}=$")
                    || p.Achievements == null || p.Achievements.Any(k => LiteAchievements.Find(k) == null))
                    throw new InvalidDataException("Invalid or duplicate profile in this save.");
            }
        }

        internal static void Import(LiteSaveFile data, IEnumerable<LiteSavedProfile> selected, bool all)
        {
            Validate(data);
            var targets = (all ? data.Profiles : selected).ToList();
            if (targets.Count == 0) throw new InvalidOperationException("Select at least one profile.");
            string root = Profile.DataRoot, profiles = Path.Combine(root, "profiles");
            var existing = Profile.ListSummaries();
            var old = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (ProfileSummary p in existing)
            {
                foreach (string suffix in new[]{"txt","pin","achievements"})
                {
                    string file = Path.Combine(profiles, p.Id + "." + suffix);
                    if (File.Exists(file)) old[file] = File.ReadAllBytes(file);
                }
            }
            string active = Path.Combine(root, "active_profile.txt");
            if (File.Exists(active)) old[active] = File.ReadAllBytes(active);
            if (!all && targets.Any(t => existing.Any(p => p.Id.Equals(t.Id, StringComparison.OrdinalIgnoreCase) || p.Username.Equals(t.Name, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("A selected profile already exists. No profiles were imported.");
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (all) foreach (string file in old.Keys.Where(k => k != active)) { File.Delete(file); changed.Add(file); }
                foreach (LiteSavedProfile p in targets)
                {
                    string path = Path.Combine(profiles, p.Id);
                    string[] lines = CleanProfile(p.Data).Split(new[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries);
                    changed.Add(path + ".txt");
                    AtomicWrite(path + ".txt", Encoding.UTF8.GetBytes("ProfileId=" + p.Id + "\r\nUsername=" + p.Name + "\r\n" +
                        string.Join("\r\n", lines.Where(l => !l.StartsWith("ProfileId=", StringComparison.OrdinalIgnoreCase) &&
                            !l.StartsWith("Username=", StringComparison.OrdinalIgnoreCase)))));
                    if (p.Pin != null) { changed.Add(path + ".pin"); AtomicWrite(path + ".pin", Encoding.UTF8.GetBytes(p.Pin)); }
                    changed.Add(path + ".achievements");
                    AtomicWrite(path + ".achievements", Encoding.UTF8.GetBytes(string.Join("\r\n", p.Achievements)));
                }
                if (all) { changed.Add(active); AtomicWrite(active, Encoding.UTF8.GetBytes(targets[0].Id)); }
                LocalJsonStore.ImportLiteState(data.World, targets.Select(p => p.Name), all);
            }
            catch
            {
                foreach (string path in changed)
                {
                    byte[] bytes;
                    if (old.TryGetValue(path, out bytes)) AtomicWrite(path, bytes);
                    else if (File.Exists(path)) File.Delete(path);
                }
                throw;
            }
        }

        private static void AtomicWrite(string path, byte[] bytes)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    internal sealed partial class GameForm
    {
        private void LiteTransferSave(bool export)
        {
            if (running) { menuStatus = "End the current run before transferring saves."; return; }
            try
            {
                using (FileDialog picker = export ? (FileDialog)new SaveFileDialog { FileName = "Death-Hand-Lite-Windows-" + DateTime.Now.ToString("yyyy-MM-dd") + ".dhlsave" }
                    : new OpenFileDialog { CheckFileExists = true })
                {
                    picker.InitialDirectory = LiteSaveTransfer.Downloads();
                    picker.Filter = "Death Hand Lite save (*.dhlsave)|*.dhlsave";
                    picker.DefaultExt = "dhlsave";
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    if (export) { LiteSaveTransfer.Write(picker.FileName, LiteSaveTransfer.Snapshot()); menuStatus = "All profiles exported."; return; }
                    LiteSaveFile document = LiteSaveTransfer.Read(picker.FileName);
                    using (var dialog = new Form { Text = "Import Death Hand Lite save", Width = 510, Height = 385, StartPosition = FormStartPosition.CenterParent })
                    using (var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true })
                    using (var bar = new FlowLayoutPanel { Height = 72, Dock = DockStyle.Bottom })
                    {
                        foreach (LiteSavedProfile p in document.Profiles) list.Items.Add(p.Name);
                        var import = new Button { Text = "Import selected", AutoSize = true };
                        var all = new Button { Text = "Restore all and farm", AutoSize = true };
                        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
                        bool restoreAll = false;
                        import.Click += delegate { if (list.CheckedIndices.Count > 0) dialog.DialogResult = DialogResult.OK; };
                        all.Click += delegate {
                            if (MessageBox.Show(dialog, "Replace all profiles, records and the shared farm on this device? Export your current save first if you need a copy.",
                                "Replace this device's save?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            restoreAll = true; dialog.DialogResult = DialogResult.OK;
                        };
                        bar.Controls.AddRange(new Control[]{import,all,cancel});
                        dialog.Controls.Add(list);
                        dialog.Controls.Add(new Label { Dock = DockStyle.Top, Height = 45, Text =
                            "Selected profiles bring career progress and settings. The shared economy is restored only with all profiles." });
                        dialog.Controls.Add(bar);
                        dialog.CancelButton = cancel;
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        LiteSaveTransfer.Import(document, list.CheckedIndices.Cast<int>().Select(i => document.Profiles[i]), restoreAll);
                        InvalidateProfileSummaryCache();
                        liteEarned.Clear();
                        if (restoreAll) { profileActivationReady = false; menuPage = NativeMenuPage.Profiles; menuIndex = 0; }
                        menuStatus = restoreAll ? "Complete save restored. Choose your profile." : "Selected profiles imported.";
                    }
                }
            }
            catch (Exception ex) { menuStatus = "Save transfer failed: " + ex.Message; }
        }
    }
}
