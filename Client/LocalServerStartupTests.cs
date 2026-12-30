using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class LocalServerStartupTests
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint processId);
        [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
        [DllImport("kernel32.dll")] private static extern bool FreeConsole();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);

        private static int VerifyConsole(string data)
        {
            var json = new JavaScriptSerializer();
            var record = json.DeserializeObject(File.ReadAllText(Path.Combine(data, "desktop_host.json"))) as Dictionary<string, object>;
            Require(record.ContainsKey("consolePid"), "Owned host omitted its command window PID");
            Require(record.ContainsKey("consoleOutput") && Convert.ToBoolean(record["consoleOutput"]), "Visible command window is not receiving live server stdout/stderr");
            int consolePid = Convert.ToInt32(record["consolePid"]);
            using (Process console = Process.GetProcessById(consolePid))
                Require(string.Equals(console.MainModule.FileName, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                    StringComparison.OrdinalIgnoreCase), "Host was not launched by the expected command interpreter");
            var output = Console.Out;
            var error = Console.Error;
            bool previousConsole = GetConsoleWindow() != IntPtr.Zero;
            if (previousConsole) Require(FreeConsole(), "Test could not release its inherited console");
            Require(AttachConsole(Convert.ToUInt32(record["pid"])), "Test could not attach to the hosted console");
            try { Require(GetConsoleWindow() != IntPtr.Zero && IsWindowVisible(GetConsoleWindow()), "Local server command window is hidden"); }
            finally { FreeConsole(); if (previousConsole) AttachConsole(uint.MaxValue); Console.SetOut(output); Console.SetError(error); }
            Console.WriteLine("Local owned server: real visible CMD window and actual Node ownership PASS");
            return consolePid;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Preview(Form form, string name)
        {
            string directory = Environment.GetEnvironmentVariable("DEAD_SIGNAL_HOST_DIALOG_PREVIEW_DIR");
            if (string.IsNullOrWhiteSpace(directory)) return;
            Directory.CreateDirectory(directory);
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(Path.Combine(directory, name + ".png"));
            }
        }

        internal static void Run()
        {
            Application.EnableVisualStyles();
            string normalized;
            foreach (string address in new[] { "192.168.1.20:3001", "localhost", "https://world.example.test", "http://[::1]:3001" })
                Require(LocalServerStartup.TryAddress(address, out normalized), "Valid address refused: " + address);
            foreach (string address in new[] { "", "file:///tmp/test", "ftp://example.test", "http://user:secret@example.test", "http://example.test/?secret=test", "http://example.test/#test" })
                Require(!LocalServerStartup.TryAddress(address, out normalized), "Unsafe address accepted: " + address);
            Require(LocalServerStartup.Host(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), "").Error.Contains("complete matching Server folder"),
                "Client-only install tried to start an unrelated server.");
            int calls = 0;
            using (var clicks = new System.Windows.Forms.Timer { Interval = 50 })
            {
                clicks.Tick += delegate {
                    foreach (Form form in Application.OpenForms)
                    {
                        if (form.Text != "Death Hand Local - Choose how to play") continue;
                        Preview(form, "startup-host-join-offline");
                        foreach (Control control in form.Controls)
                            if (control is Button && control.Text.StartsWith("Start My Server")) { ((Button)control).PerformClick(); return; }
                    }
                };
                clicks.Start();
                LocalServerSelection selected = LocalServerStartup.Choose("http://127.0.0.1:1", "", delegate {
                    calls++; Thread.Sleep(150);
                    return new LocalServerSelection { Url = "http://127.0.0.1:3001", Code = "TEST-CODE", Health = new NativeServerResult { Ok = true } };
                });
                Require(calls == 1 && !selected.Offline && selected.Code == "TEST-CODE", "Startup host choice did not await readiness exactly once.");
            }
            using (var clicks = new System.Windows.Forms.Timer { Interval = 50 })
            {
                int stage = 0;
                clicks.Tick += delegate {
                    foreach (Form form in Application.OpenForms)
                    {
                        if (stage == 0 && form.Text == "Death Hand Local - Choose how to play")
                        {
                            foreach (Control control in form.Controls)
                                if (control is Button && control.Text.StartsWith("Join Another Server")) { stage = 1; ((Button)control).PerformClick(); return; }
                        }
                        else if (stage == 1 && form.Text == "Join a Local server")
                        {
                            Preview(form, "startup-join-address-code"); stage = 2; form.Close(); return;
                        }
                        else if (stage == 2 && form.Text == "Death Hand Local - Choose how to play") { form.Close(); return; }
                    }
                };
                clicks.Start();
                Require(LocalServerStartup.Choose("http://127.0.0.1:1", "", delegate { throw new Exception("Offline started a server"); }).Offline,
                    "Closing the choice did not preserve offline play.");
            }
            GameForm.RunLocalServerSessionTest();
            Console.WriteLine("Local startup address safety, missing Server folder, host/offline dialogs, responsive readiness and profile endpoint binding PASS");
        }

        internal static void RunLiveHost()
        {
            string data = Path.Combine(Path.GetTempPath(), "death-hand-local-host-live-" + Guid.NewGuid().ToString("N"));
            string previous = Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_TEST_IDENTITY");
            var json = new JavaScriptSerializer();
            LocalServerSelection host = null;
            int consolePid = 0;
            bool passed = false;
            try
            {
                Directory.CreateDirectory(data);
                File.WriteAllText(Path.Combine(data, "desktop_host.error.json"), json.Serialize(new { nonce = "stale-fixture-error", code = 23 }));
                host = LocalServerStartup.Host(LocalServerStartup.ServerDirectory, "http://127.0.0.1:1", data);
                Require(host.Error.Length == 0, "Host launcher failed: " + host.Error);
                consolePid = VerifyConsole(data);
                Require(host.Health.Version == NativeServerClient.ProtocolVersion, "Own server has a mismatched version");
                Dictionary<string, object> state = json.DeserializeObject(File.ReadAllText(Path.Combine(data, "local_state.json"))) as Dictionary<string, object>;
                Require(((Dictionary<string, object>)state["users"]).Count == 0, "Starting a server automatically claimed a profile");
                LocalServerSelection again = LocalServerStartup.Host(LocalServerStartup.ServerDirectory, host.Url, data);
                Require(again.Error.Length == 0 && again.Url == host.Url && again.Code == host.Code, "Relaunch did not reuse its own world/server");
                Require(VerifyConsole(data) == consolePid, "Relaunch duplicated the command window");
                Require(LocalServerStartup.Check(host.Url, "WRONG-CODE").Error.Length > 0, "Wrong server code was accepted");
                GameForm.RunLocalHostedProfileRecoveryTest(host);
                var smpOwner = new Profile { ServerUrl = host.Url, ServerCode = host.Code, Username = "DesktopHostClient" };
                Require(new NativeServerClient(smpOwner).AccountRequest("register", new Dictionary<string, object> {
                    { "password", "Disposable desktop SMP passphrase 431!" } }).Ok, "Desktop SMP fixture account registration failed.");
                Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_TEST_IDENTITY", json.Serialize(smpOwner));
                GameForm.RunSmpLaunchSelfTest();
                Console.WriteLine("Bundled desktop host, logged-out readiness, same-world reuse, code validation and actual C# SMP arrival PASS");
                passed = true;
            }
            finally
            {
                Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_TEST_IDENTITY", previous);
                string recordPath = Path.Combine(data, "desktop_host.json");
                if (File.Exists(recordPath))
                {
                    var record = json.DeserializeObject(File.ReadAllText(recordPath)) as Dictionary<string, object>;
                    using (Process child = Process.GetProcessById(Convert.ToInt32(record["pid"])))
                    {
                        IntPtr ownedHandle = child.Handle;
                        var stopInfo = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"),
                            "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(LocalServerStartup.ServerDirectory, "stop_desktop_server.ps1") + "\" -DataDirectory \"" + data + "\"") {
                            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
                        using (Process stop = Process.Start(stopInfo))
                        {
                            stop.StandardInput.WriteLine("STOP"); stop.StandardInput.Close();
                            Require(stop.WaitForExit(30000), "Stop launcher failed to complete");
                            string output = stop.StandardOutput.ReadToEnd() + stop.StandardError.ReadToEnd();
                            Require(stop.ExitCode == 0 && output.Contains("saved data preserved"), "Stop launcher did not confirm successful save: " + output);
                        }
                        Require(child.WaitForExit(25000), "Desktop server did not flush and stop gracefully; fixture retained at " + data);
                        Require(child.ExitCode == 0, "Desktop server persistence failed; fixture retained at " + data);
                    }
                    Require(!File.Exists(recordPath), "Shutdown retained the owned endpoint record");
                    if (consolePid != 0) {
                        try {
                            using (Process console = Process.GetProcessById(consolePid))
                                Require(console.WaitForExit(10000), "Graceful server stop left a command window running");
                        } catch (ArgumentException) { }
                    }
                    // Windows can hold the server's image briefly beyond the exit callback.
                    Thread.Sleep(300);
                }
                if (passed && Directory.Exists(data)) Directory.Delete(data, true);
            }
        }
    }

    internal sealed partial class GameForm
    {
        internal static void RunLocalHostedProfileRecoveryTest(LocalServerSelection host)
        {
            string previous = Profile.TestDataDirectory;
            string directory = Path.Combine(Path.GetTempPath(), "death-hand-host-profile-" + Guid.NewGuid().ToString("N"));
            Profile.TestDataDirectory = directory;
            try
            {
                var seed = new Profile { ProfileId = "owner-original", Username = "HostedSavedProfile", ServerUrl = host.Url,
                    ServerCode = host.Code };
                const string password = "Disposable owned host passphrase 431!";
                RequireShooter(new NativeServerClient(seed).AccountRequest("register", new Dictionary<string, object> {
                    { "password", password } }).Ok, "Cannot register isolated existing host profile.");
                var imported = Profile.CreateFromServerSummary(new ProfileSummary { Username = seed.Username, UserId = seed.UserId, IsServerProfile = true }, host.Url);
                imported.ServerCode = host.Code;
                RequireShooter(string.IsNullOrEmpty(imported.Token), "Directory import unexpectedly exposed a token.");
                var guest = new LocalServerSelection { Url = host.Url, Code = host.Code, Health = host.Health };
                RequireShooter(!LocalServerStartup.RestoreOwnedProfile(guest, imported) && string.IsNullOrEmpty(imported.Token),
                    "Join Another Server recovered owner credentials.");
                NativeServerResult denied = new NativeServerClient(imported).Login();
                RequireShooter(!denied.Ok && denied.ErrorCode == "ACCOUNT_AUTH_REQUIRED", "Remote login accepted a directory profile without its token.");
                RequireShooter(!LocalServerStartup.RestoreOwnedProfile(host, imported), "Disk recovery bypassed an existing password.");
                foreach (var impostor in new[] {
                    new LocalServerSelection { Url = host.Url, Code = "WRONG-CODE", OwnedDataDirectory = host.OwnedDataDirectory },
                    new LocalServerSelection { Url = "http://127.0.0.1:1", Code = host.Code, OwnedDataDirectory = host.OwnedDataDirectory },
                    new LocalServerSelection { Url = host.Url, Code = host.Code, OwnedDataDirectory = directory }
                }) RequireShooter(!LocalServerStartup.RestoreOwnedProfile(impostor, imported), "Unverified host recovered credentials.");
                RunAuthorityFixture(delegate(GameForm form) {
                    form.running = false;
                    form.online.ClearAll();
                    form.profileDirectoryReady = true;
                    form.localServerSession = guest;
                    form.profile.CopyFrom(imported);
                    form.SwitchLocalProfile(imported.ProfileId);
                    form.CompleteProfileActivationMenu();
                    RequireShooter(!form.onlineReady && form.menuPage == NativeMenuPage.Profiles &&
                        form.menuStatus.StartsWith("Profile login failed"), "Failed guest activation silently entered mode selection.");
                    form.localServerSession = host;
                    RequireShooter(new NativeServerClient(imported).AccountRequest("login", new Dictionary<string, object> {
                        { "password", password } }).Ok, "Correct password did not authenticate imported profile.");
                    seed.Token = imported.Token;
                    form.SwitchLocalProfile(imported.ProfileId);
                    form.CompleteProfileActivationMenu();
                    RequireShooter(form.onlineReady && form.menuPage == NativeMenuPage.Main && form.profile.UserId == seed.UserId && form.profile.Token == seed.Token,
                        "Own-host selection failed to restore and authenticate the existing profile.");
                    RequireShooter(form.localServerSession == host && !string.IsNullOrEmpty(host.OwnedDataDirectory),
                        "Successful login discarded proof of host ownership.");
                    Profile saved = Profile.LoadById(imported.ProfileId);
                    RequireShooter(saved.Token == seed.Token && saved.UserId == seed.UserId, "Recovered credentials were not saved for relaunch.");
                    form.menuPage = NativeMenuPage.ExplorationSmp;
                    form.StartExplorationSmpWorld();
                    Stopwatch wait = Stopwatch.StartNew();
                    while (form.explorationSmpJoinPending && wait.Elapsed.TotalSeconds < 35) {
                        form.explorationSmpRequests.Drain(); Thread.Sleep(10);
                    }
                    RequireShooter(form.running && form.explorationSmpActive && !form.paused && form.explorationSmpInventory != null,
                        "Recovered host profile cannot enter actual SMP: " + form.menuStatus);
                    form.EndSmpWorldSession();
                    wait.Restart();
                    while (form.explorationSmpRequests.Count > 0 && wait.Elapsed.TotalSeconds < 10) {
                        form.explorationSmpRequests.Drain(); Thread.Sleep(10);
                    }
                    RequireShooter(form.explorationSmpRequests.Count == 0, "Recovered SMP session did not detach.");
                    form.running = false; form.explorationSmpActive = false;
                    var fresh = Profile.CreateNew("HostedNewProfile", host.Url);
                    fresh.ServerCode = host.Code;
                    RequireShooter(new NativeServerClient(fresh).AccountRequest("register", new Dictionary<string, object> {
                        { "password", password } }).Ok, "New password profile did not register.");
                    form.SwitchLocalProfile(fresh.ProfileId);
                    RequireShooter(form.onlineReady && !string.IsNullOrEmpty(form.profile.UserId) && !string.IsNullOrEmpty(form.profile.Token),
                        "Own hosting no longer creates a new profile normally.");
                    var stale = Profile.LoadById(imported.ProfileId);
                    stale.Token = "isolated-stale-token"; stale.UserId = "stale-id"; stale.Save();
                    form.SwitchLocalProfile(imported.ProfileId);
                    RequireShooter(!form.onlineReady && !LocalServerStartup.RestoreOwnedProfile(host, stale),
                        "Owned host bypassed password protection for stale credentials.");
                    RequireShooter(new NativeServerClient(stale).AccountRequest("login", new Dictionary<string, object> {
                        { "password", password } }).Ok, "Password did not recover stale remembered session.");
                    form.SwitchLocalProfile(imported.ProfileId);
                    RequireShooter(form.onlineReady && form.profile.UserId == seed.UserId,
                        "Password recovery lost the existing account identity.");
                    form.localServerSession = new LocalServerSelection { Offline = true };
                    form.SwitchLocalProfile(fresh.ProfileId);
                    form.CompleteProfileActivationMenu();
                    RequireShooter(!form.onlineReady && form.menuPage == NativeMenuPage.Main, "Offline profile selection now needs a server.");
                    form.ReleaseProfileLock();
                });
                Console.WriteLine("Password account/disk-bypass rejection, selected encrypted sessions, actual SMP entry, stale-session sign-in and offline profiles PASS");
            }
            finally
            {
                Profile.TestDataDirectory = previous;
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        internal static void RunLocalServerSessionTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-host-session-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(delegate(GameForm form) {
                    form.localServerSession = new LocalServerSelection { Url = "http://127.0.0.1:3001", Code = "OWN-CODE" };
                    form.profile.CopyFrom(new Profile { Username = "NewProfile", ServerUrl = "http://127.0.0.1:9999", ServerCode = "OTHER-CODE",
                        UserId = "foreign-account", Token = "foreign-session", TrustedLanOrigin = "http://127.0.0.1:9999" });
                    form.profile.BindSessionToCurrentHostIfUnscoped();
                    form.ApplyLocalServerSession();
                    RequireShooter(form.profile.ServerUrl == form.localServerSession.Url && form.profile.ServerCode == "OWN-CODE", "Profile switch changed the selected server");
                    RequireShooter(form.profile.Token.Length == 0 && form.profile.UserId.Length == 0 && form.profile.TrustedLanOrigin.Length == 0,
                        "Changing host retained a foreign account or transport consent");
                    form.profile.UserId = "owned-account";
                    form.profile.AcceptServerSession("owned-session");
                    form.ApplyLocalServerSession();
                    RequireShooter(form.profile.Token == "owned-session" && form.profile.UserId == "owned-account",
                        "Reapplying the same host discarded its authenticated session");
                    form.localServerSession.Code = "ROTATED-CODE";
                    form.ApplyLocalServerSession();
                    RequireShooter(form.profile.Token.Length == 0 && form.profile.UserId.Length == 0,
                        "Changing server identity retained the old session");
                    form.localServerSession = new LocalServerSelection { Offline = true };
                    form.profile.ServerUrl = "http://127.0.0.1:9999";
                    form.ApplyLocalServerSession();
                    RequireShooter(form.profile.ServerUrl.EndsWith(":9999"), "Offline selection overwrote saved connection preferences");
                    form.RememberLocalServerSelection();
                    RequireShooter(!form.localServerSession.Offline && form.localServerSession.Url == form.profile.ServerUrl,
                        "Manual settings connection remained locked offline");
                });
            }
            finally { Profile.TestDataDirectory = previous; }
        }
    }
}
