using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class LocalServerSelection
    {
        internal string Url = "", Code = "", Error = "";
        internal bool Offline;
        internal NativeServerResult Health;
        internal string OwnedDataDirectory = "";
    }

    internal static class LocalServerStartup
    {
        internal static string ServerDirectory
        {
            get { return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "Server")); }
        }

        internal static LocalServerSelection Choose(string currentUrl, string currentCode, Func<LocalServerSelection> hostOverride = null)
        {
            while (true)
            {
                int choice = 2;
                using (Form dialog = Dialog("Death Hand Local - Choose how to play", 630, 370))
                {
                    dialog.Controls.Add(new Label { Text = "Your server or a friend's?", Font = new Font("Segoe UI", 18, FontStyle.Bold), Bounds = new Rectangle(24, 20, 580, 38) });
                    Button own = ChoiceButton("Start My Server", "Single player SMP and friends in your own saved world", 78);
                    Button join = ChoiceButton("Join Another Server", "Enter an address and short code, or find a LAN host", 165);
                    Button offline = ChoiceButton("Play Offline", "Bunker / Colditz survival and bots; SMP needs a server", 252);
                    own.Click += delegate { choice = 0; dialog.DialogResult = DialogResult.OK; };
                    join.Click += delegate { choice = 1; dialog.DialogResult = DialogResult.OK; };
                    offline.Click += delegate { choice = 2; dialog.DialogResult = DialogResult.OK; };
                    dialog.Controls.AddRange(new Control[] { own, join, offline });
                    dialog.AcceptButton = own; dialog.CancelButton = offline;
                    dialog.Controls.Add(new Label { Text = "Enter / A: select     Tab / D-pad: move     Esc / B: offline", Bounds = new Rectangle(24, 338, 580, 24) });
                    using (var pad = ControllerNavigation(dialog, own, join, offline)) dialog.ShowDialog();
                }
                if (choice == 2) return new LocalServerSelection { Offline = true };
                LocalServerSelection result;
                if (choice == 0) result = Busy("Starting your Local server", hostOverride ?? (() => Host(ServerDirectory, currentUrl)));
                else
                {
                    string url = currentUrl, code = currentCode;
                    if (!JoinAddress(ref url, ref code)) continue;
                    result = Busy("Checking the Local server", () => Check(url, code));
                }
                if (result.Error.Length == 0) return result;
                MessageBox.Show(result.Error, "Local server connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        internal static LocalServerSelection Check(string address, string code)
        {
            string url;
            if (!TryAddress(address, out url)) return new LocalServerSelection { Error = "Enter an HTTP/HTTPS server address, such as 192.168.1.20:3000. Credentials, query strings and fragments are not allowed." };
            var profile = new Profile { ServerUrl = url, ServerCode = Profile.NormalizeServerCode(code) };
            // A non-empty sentinel prevents health from writing any startup profile.
            bool missingCode = profile.ServerCode.Length == 0;
            if (missingCode) profile.ServerCode = "HEALTH-ONLY";
            NativeServerResult health = new NativeServerClient(profile).ServerHealth();
            if (missingCode) profile.ServerCode = "";
            if (!health.Ok) return new LocalServerSelection { Error = "Cannot reach a Local server at " + url + ".\n\n" + health.Error };
            if (missingCode && new Uri(url).IsLoopback) profile.ServerCode = health.ServerCode;
            if (profile.ServerCode.Length == 0) return new LocalServerSelection { Error = "Enter the short code provided by the host." };
            if (Profile.NormalizeServerCode(health.ServerCode) != profile.ServerCode)
                return new LocalServerSelection { Error = "That short code does not identify this server. Check the address and the host's code." };
            return new LocalServerSelection { Url = url, Code = profile.ServerCode, Health = health };
        }

        internal static bool TryAddress(string value, out string normalized)
        {
            normalized = "";
            string text = (value ?? "").Trim();
            if (text.Length == 0 || text.Length > 2048) return false;
            if (!text.Contains("://")) text = "http://" + text;
            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") ||
                string.IsNullOrWhiteSpace(uri.Host) || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
            normalized = Profile.NormalizeServerUrl(text);
            return true;
        }

        private static Dictionary<string, object> Record(string path)
        {
            try { return new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static string Field(Dictionary<string, object> record, string key)
        {
            object value;
            return record != null && record.TryGetValue(key, out value) ? Convert.ToString(value) : "";
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

        private static bool IsOwnedListener(string url, string data, string node)
        {
            // The identity alone is not ownership proof: it could have been
            // copied. Require this data directory's live writer and bundled exe.
            IntPtr table = IntPtr.Zero;
            try
            {
                Uri endpoint = new Uri(url);
                if (!endpoint.IsLoopback) return false;
                int size = 0;
                GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0);
                if (size < 4 || size > 16 * 1024 * 1024) return false;
                table = Marshal.AllocHGlobal(size);
                if (GetExtendedTcpTable(table, ref size, false, 2, 3, 0) != 0) return false;
                int rows = Marshal.ReadInt32(table);
                if (rows < 0 || rows > (size - 4) / 24) return false;
                for (int i = 0; i < rows; i++)
                {
                    int row = 4 + i * 24;
                    int port = (Marshal.ReadByte(table, row + 8) << 8) | Marshal.ReadByte(table, row + 9);
                    if (port != endpoint.Port || Marshal.ReadInt32(table, row) != 2) continue;
                    int pid = Marshal.ReadInt32(table, row + 20);
                    if (Directory.GetFiles(data, "local_state.json.writer-" + pid + "-*.lock").Length == 0) continue;
                    using (Process process = Process.GetProcessById(pid))
                        if (string.Equals(Path.GetFullPath(process.MainModule.FileName), Path.GetFullPath(node), StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception) { return false; }
            finally { if (table != IntPtr.Zero) Marshal.FreeHGlobal(table); }
            return false;
        }

        internal static LocalServerSelection Host(string directory, string previousUrl, string fixtureData = null)
        {
            directory = Path.GetFullPath(directory);
            string node = Path.Combine(directory, "runtime", "node.exe");
            string server = Path.Combine(directory, "local_server.js");
            string preload = Path.Combine(directory, "desktop_host.js");
            string launcher = Path.Combine(directory, "start_desktop_server.bat");
            if (!File.Exists(node) || !File.Exists(server) || !File.Exists(preload) || !File.Exists(launcher)) return new LocalServerSelection {
                Error = "This Client folder can join servers or play offline, but starting your own server needs the complete matching Server folder beside Client. Install the complete Local package." };
            string data = fixtureData ?? Path.Combine(directory, "data");
            string mutexName = "Local\\DeathHandHost-" + Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToUpperInvariant()))).Replace('/', '_').Replace('+', '_');
            using (var gate = new Mutex(false, mutexName))
            {
                bool held = false;
                try
                {
                    try { held = gate.WaitOne(15000); } catch (AbandonedMutexException) { held = true; }
                    if (!held) return new LocalServerSelection { Error = "Another client is starting this server. Try Start My Server again shortly." };
                    Directory.CreateDirectory(data);
                    string ownCode = Profile.NormalizeServerCode(Field(Record(Path.Combine(data, "server_identity.json")), "serverCode"));
                    List<string> candidates = new List<string> { Field(Record(Path.Combine(data, "desktop_host.json")), "url"), previousUrl, "http://127.0.0.1:3000" };
                    if (ownCode.Length > 0)
                    {
                        foreach (string candidate in candidates)
                        {
                            string url;
                            if (!TryAddress(candidate, out url) || !IsOwnedListener(url, data, node)) continue;
                            LocalServerSelection existing = Check(url, ownCode);
                            if (existing.Error.Length == 0) return MatchingHost(existing, data);
                        }
                        // Covers servers started manually on non-default ports.
                        foreach (LanServerEntry entry in LanServerBrowser.Discover("local"))
                        {
                            string url = "http://127.0.0.1:" + new Uri(entry.Url).Port;
                            if (!IsOwnedListener(url, data, node)) continue;
                            LocalServerSelection existing = Check(url, ownCode);
                            if (existing.Error.Length == 0) return MatchingHost(existing, data);
                        }
                    }
                    int port = 3000;
                    try { var listener = new TcpListener(IPAddress.Any, port); listener.Start(); listener.Stop(); }
                    catch (SocketException) { port = 0; }
                    string nonce = Guid.NewGuid().ToString("N");
                    // A fixed batch name in the verified working directory keeps addresses,
                    // codes and user-selected paths out of the command interpreter's input.
                    var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                        "/d /c start_desktop_server.bat") {
                        WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = false, WindowStyle = ProcessWindowStyle.Normal };
                    var remove = new List<string>();
                    foreach (DictionaryEntry item in start.EnvironmentVariables)
                    {
                        string key = Convert.ToString(item.Key);
                        if (key.StartsWith("DEAD_SIGNAL", StringComparison.OrdinalIgnoreCase) || key.StartsWith("EXPLORATION_SMP", StringComparison.OrdinalIgnoreCase) ||
                            key.StartsWith("NODE", StringComparison.OrdinalIgnoreCase) || key.StartsWith("PG", StringComparison.OrdinalIgnoreCase) || key == "DATABASE_URL" || key == "PORT" || key == "HOST") remove.Add(key);
                    }
                    foreach (string key in remove) start.EnvironmentVariables.Remove(key);
                    start.EnvironmentVariables["PORT"] = port.ToString(); start.EnvironmentVariables["HOST"] = "0.0.0.0";
                    start.EnvironmentVariables["DEAD_SIGNAL_LOCAL_DATA_DIR"] = Path.GetFullPath(data);
                    start.EnvironmentVariables["DEAD_SIGNAL_LOCAL_CONTENT_DIR"] = Path.Combine(directory, "server_content");
                    start.EnvironmentVariables["DEAD_SIGNAL_DESKTOP_HOST_NONCE"] = nonce;
                    start.EnvironmentVariables["DEAD_SIGNAL_DESKTOP_CONSOLE"] = "1";
                    if (fixtureData != null) { start.EnvironmentVariables["DEAD_SIGNAL_CONTROL_PANEL_OPEN"] = "0"; start.EnvironmentVariables["DEAD_SIGNAL_LAN_DISCOVERY"] = "0"; }
                    using (var child = LocalServerConsole.Start(start))
                    {
                        Stopwatch wait = Stopwatch.StartNew();
                        while (wait.Elapsed.TotalSeconds < 45)
                        {
                            Dictionary<string, object> endpoint = Record(Path.Combine(data, "desktop_host.json"));
                            string url;
                            if (Field(endpoint, "nonce") == nonce && TryAddress(Field(endpoint, "url"), out url))
                            {
                                ownCode = Profile.NormalizeServerCode(Field(Record(Path.Combine(data, "server_identity.json")), "serverCode"));
                                LocalServerSelection ready = IsOwnedListener(url, data, node) ? Check(url, ownCode) : new LocalServerSelection { Error = "Waiting for the owned listener." };
                                if (ready.Error.Length == 0) return MatchingHost(ready, data);
                            }
                            Dictionary<string, object> failure = Record(Path.Combine(data, "desktop_host.error.json"));
                            if (Field(failure, "nonce") == nonce || child.HasExited)
                                return new LocalServerSelection { Error = "Your Local server did not start. No world or profile was reset.\n\nCheck the server command window and Server/data/diagnostics for the startup error." };
                            Thread.Sleep(100);
                        }
                        // Do not force-kill a process which may be committing a saved world.
                        File.WriteAllText(Path.Combine(data, "desktop_host.stop"), nonce);
                        return new LocalServerSelection { Error = "Server startup timed out; a graceful stop was requested. Check the server command window and Server/data diagnostics before retrying." };
                    }
                }
                catch (Exception ex) { return new LocalServerSelection { Error = "Unable to start your Local server: " + ex.Message }; }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }

        private static LocalServerSelection Busy(string title, Func<LocalServerSelection> action)
        {
            LocalServerSelection result = null;
            using (Form dialog = Dialog(title, 520, 150))
            {
                dialog.ControlBox = false;
                dialog.Controls.Add(new Label { Text = title + "...", Bounds = new Rectangle(24, 24, 472, 30) });
                dialog.Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, Bounds = new Rectangle(24, 68, 472, 22) });
                dialog.Shown += delegate { ThreadPool.QueueUserWorkItem(delegate {
                    try { result = action(); } catch (Exception ex) { result = new LocalServerSelection { Error = ex.Message }; }
                    dialog.BeginInvoke(new Action(dialog.Close));
                }); };
                dialog.ShowDialog();
            }
            return result ?? new LocalServerSelection { Error = "Connection was interrupted." };
        }

        private static LocalServerSelection MatchingHost(LocalServerSelection host, string data)
        {
            if (host.Health == null || host.Health.Version == NativeServerClient.ProtocolVersion && host.Health.RequiredVersion == NativeServerClient.ProtocolVersion)
            {
                host.OwnedDataDirectory = Path.GetFullPath(data);
                return host;
            }
            return new LocalServerSelection { Error = "Your own server is already running version " + host.Health.Version + ", while this client is " + NativeServerClient.ProtocolVersion +
                ". Stop it with Server/stop_desktop_server.bat (or Ctrl+C for a console host), update the complete Local installation, and choose Start My Server again. Your saved world is preserved." };
        }

        internal static bool RestoreOwnedProfile(LocalServerSelection host, Profile profile)
        {
            if (host == null || host.Offline || profile == null || string.IsNullOrEmpty(host.OwnedDataDirectory) ||
                !string.Equals(host.Url, profile.ServerUrl, StringComparison.OrdinalIgnoreCase) ||
                Profile.NormalizeServerCode(host.Code) != Profile.NormalizeServerCode(profile.ServerCode)) return false;
            try
            {
                string data = Path.GetFullPath(host.OwnedDataDirectory);
                string code = Profile.NormalizeServerCode(Field(Record(Path.Combine(data, "server_identity.json")), "serverCode"));
                if (code.Length == 0 || code != Profile.NormalizeServerCode(host.Code) ||
                    !IsOwnedListener(host.Url, data, Path.Combine(ServerDirectory, "runtime", "node.exe"))) return false;
                // Only the owner-selected host may recover its selected account from disk.
                // Never expose credentials in the public profile directory or a network route.
                string path = Path.Combine(data, "local_state.json");
                if (!File.Exists(path) || new FileInfo(path).Length > 64 * 1024 * 1024) return false;
                var state = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                object value;
                if (state == null || !state.TryGetValue("users", out value)) return false;
                var users = value as Dictionary<string, object>;
                if (users == null) return false;
                foreach (object entry in users.Values)
                {
                    var user = entry as Dictionary<string, object>;
                    if (!string.Equals(Field(user, "username"), profile.Username, StringComparison.OrdinalIgnoreCase)) continue;
                    object accountValue;
                    if (user.TryGetValue("account_security", out accountValue)) {
                        var account = accountValue as Dictionary<string, object>;
                        if (account != null && !string.IsNullOrEmpty(Field(account, "passwordHash"))) return false;
                    }
                    string id = Field(user, "id"), token = Field(user, "token");
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(token)) return false;
                    profile.UserId = id;
                    profile.AcceptServerSession(token);
                    return true;
                }
            }
            catch (Exception) { return false; }
            return false;
        }

        private static bool JoinAddress(ref string url, ref string code)
        {
            using (Form dialog = Dialog("Join a Local server", 630, 310))
            {
                var address = new TextBox { Text = url, Bounds = new Rectangle(24, 60, 580, 30) };
                var shortCode = new TextBox { Text = code, Bounds = new Rectangle(24, 132, 580, 30), MaxLength = 32 };
                var lan = new Button { Text = "Find LAN Servers", Bounds = new Rectangle(24, 202, 176, 40) };
                var connect = new Button { Text = "Connect", Bounds = new Rectangle(364, 202, 112, 40), DialogResult = DialogResult.OK };
                var back = new Button { Text = "Back", Bounds = new Rectangle(492, 202, 112, 40), DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { new Label { Text = "Server IP address / URL", Bounds = new Rectangle(24, 24, 560, 24) }, address,
                    new Label { Text = "Short code supplied by the host", Bounds = new Rectangle(24, 100, 560, 24) }, shortCode, lan, connect, back,
                    new Label { Text = "Enter / A: connect     Esc / B: back     X: find LAN", Bounds = new Rectangle(24, 268, 580, 24) } });
                dialog.AcceptButton = connect; dialog.CancelButton = back;
                lan.Click += delegate { string found = LanServerBrowser.Pick("local", address.Text); if (!string.IsNullOrEmpty(found)) { address.Text = found; shortCode.Text = ""; } };
                using (var pad = ControllerNavigation(dialog, lan, connect, back))
                {
                    if (dialog.ShowDialog() != DialogResult.OK) return false;
                    url = address.Text.Trim(); code = shortCode.Text.Trim(); return true;
                }
            }
        }

        private static Form Dialog(string title, int width, int height)
        {
            return new Form { Text = title, ClientSize = new Size(width, height), StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, Font = new Font("Segoe UI", 11),
                BackColor = Color.FromArgb(25, 28, 30), ForeColor = Color.White, AutoScaleMode = AutoScaleMode.Font };
        }

        private static Button ChoiceButton(string title, string detail, int top)
        {
            return new Button { Text = title + "\n" + detail, Bounds = new Rectangle(24, top, 580, 74), TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(42, 47, 51), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        }

        private static System.Windows.Forms.Timer ControllerNavigation(Form dialog, params Button[] choices)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 70 };
            ushort[] previous = new ushort[4];
            for (int slot = 0; slot < 4; slot++) { NativeGamepadState pad; if (NativeXInput.TryGetState(slot, out pad)) previous[slot] = pad.Buttons; }
            timer.Tick += delegate {
                for (int slot = 0; slot < 4; slot++)
                {
                    NativeGamepadState pad;
                    if (!NativeXInput.TryGetState(slot, out pad)) { previous[slot] = 0; continue; }
                    int pressed = pad.Buttons & ~previous[slot]; previous[slot] = pad.Buttons;
                    if ((pressed & NativeXInput.B) != 0) { if (dialog.CancelButton != null) dialog.CancelButton.PerformClick(); return; }
                    int selected = Array.FindIndex(choices, b => b.Focused);
                    if ((pressed & (NativeXInput.DPadDown | NativeXInput.DPadRight | NativeXInput.DPadUp | NativeXInput.DPadLeft)) != 0)
                    {
                        int delta = (pressed & (NativeXInput.DPadDown | NativeXInput.DPadRight)) != 0 ? 1 : -1;
                        choices[(Math.Max(0, selected) + choices.Length + delta) % choices.Length].Focus(); return;
                    }
                    if ((pressed & NativeXInput.X) != 0 && choices[0].Text == "Find LAN Servers") { choices[0].PerformClick(); return; }
                    if ((pressed & NativeXInput.A) != 0) { if (selected >= 0) choices[selected].PerformClick(); else if (dialog.AcceptButton != null) dialog.AcceptButton.PerformClick(); return; }
                }
            };
            timer.Start(); return timer;
        }
    }

    internal sealed partial class GameForm
    {
        private LocalServerSelection localServerSession;

        private void ChooseLocalServerOnStartup()
        {
            localServerSession = new LocalServerSelection { Offline = true };
        }

        private void ApplyLocalServerSession()
        {
            if (localServerSession == null || localServerSession.Offline) return;
            profile.ChangeServerEndpoint(localServerSession.Url, localServerSession.Code);
            profile.Save();
        }

        private void RememberLocalServerSelection()
        {
            if (localServerSession != null && !localServerSession.Offline &&
                string.Equals(localServerSession.Url, profile.ServerUrl, StringComparison.OrdinalIgnoreCase) &&
                Profile.NormalizeServerCode(localServerSession.Code) == Profile.NormalizeServerCode(profile.ServerCode)) return;
            localServerSession = new LocalServerSelection { Url = profile.ServerUrl, Code = profile.ServerCode };
        }

        private bool PrepareLocalSmpServer()
        {
            if (LiteOffline.Enabled) { menuStatus = "Hosted Exploration SMP is not part of Lite."; return false; }
            if (localServerSession == null || !localServerSession.Offline) return true;
            ChooseLocalServerOnStartup();
            if (localServerSession.Offline) { menuStatus = "Exploration SMP needs a Local server. Choose Start My Server for solo play."; return false; }
            profileDirectoryReady = localServerSession.Health != null && localServerSession.Health.Ok;
            onlineReady = false; InvalidateProfileSummaryCache();
            return true;
        }
    }
}
