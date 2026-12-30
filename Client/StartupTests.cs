using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {

        private sealed class StartupHealthServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly Thread worker;
            private volatile bool stopped;
            private Exception failure;
            internal readonly string Url;
            internal int HealthRequests;

            internal StartupHealthServer()
            {
                listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                worker = new Thread(Serve) { IsBackground = true };
                worker.Start();
            }

            private void Serve()
            {
                try
                {
                    while (!stopped)
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        stream.ReadTimeout = stream.WriteTimeout = 5000;
                        var reader = new StreamReader(stream, Encoding.UTF8);
                        string request = reader.ReadLine();
                        while (!string.IsNullOrEmpty(reader.ReadLine())) { }
                        RequireShooter(request != null && request.StartsWith("GET ", StringComparison.Ordinal),
                            "Startup attempted a state-changing request.");
                        if (request.StartsWith("GET /health ", StringComparison.Ordinal)) Interlocked.Increment(ref HealthRequests);
                        byte[] body = Encoding.UTF8.GetBytes("{\"ok\":true,\"version\":\"" + NativeServerClient.ProtocolVersion +
                            "\",\"requiredVersion\":\"" + NativeServerClient.ProtocolVersion + "\",\"profiles\":[]}");
                        byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " +
                            body.Length + "\r\n\r\n");
                        stream.Write(header, 0, header.Length);
                        stream.Write(body, 0, body.Length);
                    }
                }
                catch (Exception error) { if (!stopped) failure = error; }
            }

            public void Dispose()
            {
                stopped = true;
                listener.Stop();
                RequireShooter(worker.Join(6000), "Startup health fixture did not stop.");
                if (failure != null) throw new InvalidOperationException("Startup health fixture failed.", failure);
            }
        }

        internal static void RunStartupSelfTest()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-startup-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunProfileLoginFlowSelfTest();
                foreach (string map in new[] { "bunker", "colditz" })
                {
                    RunAuthorityFixture(delegate(GameForm form) {
                        form.selectedMapIndex = map == "colditz" ? 1 : 0;
                        form.assets.Dispose();
                        form.assets = null;
                        form.weapons = null;
                        // Execute the production bootstrap with no pre-existing weapon list.
                        form.LoadStartupContent();
                        RequireShooter(form.weapons != null && form.weapons.Length == form.content.Weapons.Count,
                            "Startup loadout is missing or belongs to the previous map.");
                        RequireShooter(form.opticHardware != null, "Startup did not prewarm optic hardware.");
                        for (int i = 0; i < form.weapons.Length; i++)
                            RequireShooter(form.weapons[i].Id == form.content.Weapons[i].Id, "Startup weapon identity mismatch.");
                        Console.WriteLine(ClientEdition + "/" + map + " production content bootstrap PASS");
                    });
                    using (var server = new StartupHealthServer())
                    {
                        RunNormalStartupWindow(map, delegate(Profile profile) { profile.ServerUrl = server.Url; });
                        RequireShooter(string.Equals(ClientEdition, "local", StringComparison.Ordinal) || server.HealthRequests > 0,
                            "Native startup bypassed its server health check.");
                        RequireShooter(!string.Equals(ClientEdition, "local", StringComparison.Ordinal) || server.HealthRequests == 0,
                            "Local offline startup unexpectedly required a server.");
                    }
                }
            }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }

        internal static void RunStartupWindowProbe(string map)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-startup-window-" + Guid.NewGuid().ToString("N"));
            try { RunNormalStartupWindow(map == "colditz" ? "colditz" : "bunker", delegate(Profile p) { }); }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }

        private static void RunNormalStartupWindow(string map, Action<Profile> serverSelection = null)
        {
            new Profile { ProfileId = "startup-test", Username = "StartupTest", SelectedMapId = map,
                ControllerEnabled = false, ServerUrl = "http://127.0.0.1:1" }.Save();
            using (var form = new GameForm(false, null, false, serverSelection))
            using (var check = new System.Windows.Forms.Timer { Interval = 100 })
            {
                Exception failure = null;
                bool passed = false;
                form.WindowState = FormWindowState.Normal;
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(-30000, -30000);
                form.ClientSize = new System.Drawing.Size(960, 540);
                form.ShowInTaskbar = false;
                form.controllerPromptInFlight = form.splitScreenPromptInFlight = true;
                form.audio.Enabled = false;
                var elapsed = new Stopwatch();
                check.Tick += delegate {
                    try
                    {
                        RequireShooter(elapsed.Elapsed.TotalSeconds < 20, "Normal startup never rendered its profile menu.");
                        if (elapsed.Elapsed.TotalSeconds < 1) return;
                        // Off-screen Windows surfaces can suppress WM_PAINT; run the same
                        // production presenter explicitly without taking over the user's desktop.
                        using (var image = new System.Drawing.Bitmap(960, 540))
                        using (var graphics = System.Drawing.Graphics.FromImage(image))
                        {
                            form.OnPaint(new PaintEventArgs(graphics, form.ClientRectangle));
                            RequireShooter(form.menuHitTargets.Count > 0, "Profile menu has no mouse targets.");
                            string directory = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics", "startup_" + NativeServerClient.ProtocolVersion);
                            Directory.CreateDirectory(directory);
                            image.Save(Path.Combine(directory, ClientEdition + "_" + map + "_profiles.png"));
                        }
                        RequireShooter(form.menuPage == NativeMenuPage.Profiles && !form.running && form.paused,
                            "Normal startup skipped logged-out profile selection.");
                        RequireShooter(form.weapons != null && form.weapons.Length > 0, "Normal startup has no loadout.");
                        int oldIndex = form.menuIndex;
                        form.OnKeyDown(form, new KeyEventArgs(Keys.Down));
                        form.OnKeyUp(form, new KeyEventArgs(Keys.Down));
                        RequireShooter(form.menuIndex != oldIndex, "Profile menu did not respond to keyboard navigation.");
                        Console.WriteLine(ClientEdition + "/" + map + " normal constructor/window/menu/input PASS; mouse targets=" + form.menuHitTargets.Count);
                        passed = true;
                        check.Stop();
                        form.Close();
                    }
                    catch (Exception error) { failure = error; check.Stop(); form.Close(); }
                };
                form.Shown += delegate { elapsed.Start(); check.Start(); };
                try
                {
                    Application.Run(form);
                    if (failure != null) throw failure;
                    RequireShooter(passed, "Normal startup window closed before verification.");
                }
                finally
                {
                    check.Stop();
                    form.timer.Stop();
                    form.ClearShooterCapture();
                    form.timer.Dispose();
                    form.socketClient.Dispose();
                    form.audio.Dispose();
                    form.voice.Dispose();
                    form.assets.Dispose();
                    form.frame.Dispose();
                    form.splitViewFrame.Dispose();
                    form.menuHitScratch.Dispose();
                    form.minimapStaticFrame.Dispose();
                    foreach (System.Drawing.SolidBrush brush in form.wallShadeBrushes) brush.Dispose();
                    form.wallSideShadeBrush.Dispose();
                    form.drawCache.Dispose();
                }
            }
        }
    }
}
