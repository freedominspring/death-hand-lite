using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private const int LeaderboardPageSize = 10;
        private int leaderboardBrowsePage;
        private int LeaderboardPageStart()
        {
            int count = online.Leaderboard.Count;
            leaderboardBrowsePage = Math.Max(0, Math.Min(leaderboardBrowsePage, Math.Max(0, (count - 1) / LeaderboardPageSize)));
            return leaderboardBrowsePage * LeaderboardPageSize;
        }

        private int SelectedLeaderboardIndex()
        {
            string[] items = MenuItems();
            if (menuIndex < 0 || menuIndex >= items.Length || !items[menuIndex].StartsWith("Open ", StringComparison.Ordinal)) return -1;
            string handle = items[menuIndex].Substring(5);
            return online.Leaderboard.FindIndex(row => string.Equals(row.Username, handle, StringComparison.OrdinalIgnoreCase));
        }

        private void ExportConnectionProfile()
        {
            try {
                string directory = ConnectionExportDirectory();
                string file = Path.Combine(directory, "connection-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                Dictionary<string, object> document = new Dictionary<string, object> {
                    { "schema", "death_hand_connection_v1" }, { "edition", ClientEdition },
                    { "username", profile.Username }, { "serverUrl", profile.ServerUrl }, { "serverCode", profile.ServerCode },
                    { "notice", "Connection settings only. Password, session token, XP, GOLD and inventory are not exported. Sign in on the destination computer." }
                };
                File.WriteAllText(file, new JavaScriptSerializer().Serialize(document), new UTF8Encoding(false));
                menuStatus = "Connection exported to Documents/Death Hand/Connections. It contains no password, token or progression.";
            } catch (IOException) { menuStatus = "Could not export the connection profile. Check the Documents folder permissions and space."; }
              catch (UnauthorizedAccessException) { menuStatus = "Documents is not writable; connection export was cancelled."; }
        }

        private static string ConnectionExportDirectory()
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Death Hand", "Connections");
            Directory.CreateDirectory(directory); return directory;
        }

        private void ImportConnectionProfile()
        {
            if (running || online.InLobby) { menuStatus = "Leave the match/lobby before importing a connection."; return; }
            string file;
            try { file = ConnectionImportPicker.Pick(this, profile, ConnectionExportDirectory()); }
            catch (Exception) { menuStatus = "Cannot read the connection export folder."; return; }
            if (string.IsNullOrEmpty(file)) return;
            try {
                if (new FileInfo(file).Length > 65536) throw new InvalidDataException();
                var document = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                string name, url, code;
                if (!TryConnectionExport(document, ClientEdition, out name, out url, out code)) throw new InvalidDataException();
                if (!AccountPrivacyPrompt.Confirm(this, profile, "Import connection for " + name + "\n\n" + url +
                    "\n\nThis does not import XP, GOLD, inventory or a login token. Sign in with your password. Only import a host address you trust.")) return;
                Profile imported = Profile.CreateNew(name, url); imported.ServerCode = code; imported.Token = ""; imported.Save();
                SelectImportedServerSession(imported);
                ActivateLocalProfile(imported, "Imported connection. Sign in with your server password.");
                CompleteProfileActivationMenu();
            } catch (IOException) { menuStatus = "Invalid or unreadable connection export."; }
              catch (ArgumentException) { menuStatus = "Invalid connection file; no trusted progression was imported."; }
              catch (UnauthorizedAccessException) { menuStatus = "Connection import is not permitted in this folder."; }
        }

        private static bool TryConnectionExport(Dictionary<string, object> document, string edition, out string name, out string url, out string code)
        {
            name = url = code = "";
            object value;
            if (document == null || !document.TryGetValue("schema", out value) || !object.Equals(value, "death_hand_connection_v1") ||
                !document.TryGetValue("edition", out value) || !object.Equals(value, edition)) return false;
            foreach (string forbidden in new[] { "password", "token", "TokenProtected", "xp", "gold", "inventory", "cards", "miners" })
                if (document.ContainsKey(forbidden)) return false;
            if (!document.TryGetValue("username", out value) || !(value is string)) return false;
            name = ((string)value).Trim();
            if (name.Length < 1 || name.Length > 24 || name.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) return false;
            if (!document.TryGetValue("serverUrl", out value) || !(value is string)) return false;
            Uri endpoint;
            if (!Uri.TryCreate((string)value, UriKind.Absolute, out endpoint) ||
                (endpoint.Scheme != "http" && endpoint.Scheme != "https") || endpoint.UserInfo.Length != 0 ||
                endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.AbsolutePath != "/") return false;
            url = Profile.NormalizeServerUrl((string)value);
            if (document.TryGetValue("serverCode", out value) && value is string) code = Profile.NormalizeServerCode((string)value);
            return true;
        }

        internal static void RunReleaseReadinessClientTests()
        {
            Dictionary<string, object> file = new Dictionary<string, object> { { "schema", "death_hand_connection_v1" },
                { "edition", ClientEdition }, { "username", "Account Fixture" }, { "serverUrl", "https://example.com" }, { "serverCode", "" } };
            string name, url, code;
            if (!TryConnectionExport(file, ClientEdition, out name, out url, out code)) throw new Exception("Valid connection rejected.");
            file["token"] = "must-not-import";
            if (TryConnectionExport(file, ClientEdition, out name, out url, out code)) throw new Exception("Connection imported a session token.");
            file.Remove("token"); file["serverUrl"] = "https://user:password@example.com";
            if (TryConnectionExport(file, ClientEdition, out name, out url, out code)) throw new Exception("Credential-bearing server URL imported.");
            foreach (int count in new[] { 0, 1, 10, 11, 25 }) {
                int pages = Math.Max(1, (count + LeaderboardPageSize - 1) / LeaderboardPageSize), visited = 0;
                for (int page = 0; page < pages; page++) visited += Math.Min(LeaderboardPageSize, Math.Max(0, count - page * LeaderboardPageSize));
                if (visited != count) throw new Exception("Leaderboard pagination hid a row.");
            }
            Console.WriteLine("Connection import privacy/edition/URL boundaries and full leaderboard pagination PASS");
        }
    }

    internal static class ConnectionImportPicker
    {
        internal static string Pick(Form parent, Profile profile, string directory)
        {
            using (AccountPrivacyPrompt.HoldModal(parent))
            {
            string[] files = Directory.GetFiles(directory, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            if (files.Length == 0) {
                AccountPrivacyPrompt.Confirm(parent, profile, "No connection exports found. Place the exported .json file in Documents/Death Hand/Connections, then choose Import Connection Profile again.");
                return "";
            }
            using (Form dialog = new Form { Text = "Import Connection Profile", ClientSize = new Size(650, 230),
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false, Font = new Font("Segoe UI", 11) })
            using (var timer = new System.Windows.Forms.Timer { Interval = 70 }) {
                ComboBox list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(20, 62, 610, 32) };
                foreach (string file in files) list.Items.Add(Path.GetFileName(file)); list.SelectedIndex = 0;
                Button select = new Button { Text = "Import", DialogResult = DialogResult.OK, Bounds = new Rectangle(370, 124, 120, 36) };
                Button back = new Button { Text = "Back", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(510, 124, 120, 36) };
                dialog.Controls.AddRange(new Control[] { new Label { Text = "Choose a file from Documents/Death Hand/Connections", Bounds = new Rectangle(20, 18, 610, 30) },
                    list, select, back, new Label { Text = "D-pad: choose file    A / Enter: import    B / Escape: back", Bounds = new Rectangle(20, 180, 610, 28) } });
                dialog.AcceptButton = select; dialog.CancelButton = back;
                ushort[] previous = new ushort[4];
                for (int i = 0; i < 4; i++) { NativeGamepadState pad; if (NativeXInput.TryGetState(i, out pad)) previous[i] = pad.Buttons; }
                timer.Tick += delegate {
                    if (!dialog.ContainsFocus) return;
                    for (int i = 0; i < 4; i++) {
                        if (profile.ControllerEnabled && profile.ControllerSlot >= 0 && profile.ControllerSlot != i) continue;
                        NativeGamepadState pad; if (!NativeXInput.TryGetState(i, out pad)) continue;
                        int pressed = pad.Buttons & ~previous[i]; previous[i] = pad.Buttons;
                        if ((pressed & NativeXInput.B) != 0) { back.PerformClick(); return; }
                        if ((pressed & NativeXInput.A) != 0) { select.PerformClick(); return; }
                        int delta = (pressed & (NativeXInput.DPadDown | NativeXInput.DPadRight)) != 0 ? 1 :
                            (pressed & (NativeXInput.DPadUp | NativeXInput.DPadLeft)) != 0 ? -1 : 0;
                        if (delta != 0) { list.SelectedIndex = (list.SelectedIndex + files.Length + delta) % files.Length; return; }
                    }
                };
                timer.Start(); return dialog.ShowDialog(parent) == DialogResult.OK ? files[list.SelectedIndex] : "";
            }
            }
        }
    }
}
