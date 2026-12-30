using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class UiFrameTimerTests
    {
        private sealed class Host : Form { internal void Recreate() { RecreateHandle(); } }
        internal static void Run()
        {
            Exception failure = null;
            using (var host = new Host())
            using (var frames = new UiFrameTimer(host))
            using (var supervisor = new System.Windows.Forms.Timer())
            {
                host.Text = "Frame scheduler regression"; host.ClientSize = new Size(240, 80);
                int thread = Thread.CurrentThread.ManagedThreadId, ticks = 0, phase = 0, stopped = 0;
                bool inside = false; var pause = new Stopwatch(); var deadline = Stopwatch.StartNew();
                frames.Interval = 1;
                frames.Tick += delegate
                {
                    try
                    {
                        if (inside || Thread.CurrentThread.ManagedThreadId != thread) throw new Exception("Frame callback left the UI thread or reentered.");
                        inside = true; ticks++;
                        if (ticks == 5) { frames.Stop(); phase = 1; stopped = ticks; pause.Restart(); }
                        if (ticks == 10) { host.Recreate(); frames.Interval = 3; phase = 3; }
                        if (ticks == 12) Thread.Sleep(40);
                        if (ticks == 20) { frames.Dispose(); phase = 4; stopped = ticks; pause.Restart(); }
                    }
                    catch (Exception ex) { failure = ex; host.Close(); }
                    finally { inside = false; }
                };
                supervisor.Interval = 25;
                supervisor.Tick += delegate
                {
                    try
                    {
                        if (deadline.Elapsed.TotalSeconds > 5) throw new Exception("Frame scheduler stalled.");
                        if ((phase == 1 || phase == 4) && ticks != stopped) throw new Exception("Stopped/disposed scheduler delivered a callback.");
                        if (phase == 1 && pause.ElapsedMilliseconds > 75) { host.Recreate(); phase = 2; frames.Start(); }
                        if (phase == 4 && pause.ElapsedMilliseconds > 75) host.Close();
                    }
                    catch (Exception ex) { failure = ex; host.Close(); }
                };
                frames.Start(); // Start before the owner has a native handle.
                supervisor.Start();
                Application.Run(host);
                if (failure != null) throw failure;
                if (ticks != 20 || phase != 4) throw new Exception("Incomplete frame scheduler test.");
                Console.WriteLine("Frame scheduler PASS: UI thread, no reentrancy, start before handle, stop/resume, handle recreation, stalled UI and disposal; high-resolution=" + frames.HighResolution);
            }
        }
    }
}
