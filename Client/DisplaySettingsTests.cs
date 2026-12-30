using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDisplaySettingsSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-display-" + Guid.NewGuid().ToString("N"));
            try {
                CheckMenu(Profile.NormalizeDisplayMode("invalid") == "fullscreen", "Invalid display mode was not normalized.");
                CheckMenu(Profile.NormalizeDisplayResolution("99999x-1") == "1280x720", "Invalid resolution was accepted.");
                CheckMenu(Profile.NormalizeDisplayResolution("1920X1080") == "1920x1080", "Resolution parsing is case sensitive.");
                CheckMenu(Profile.CycleDisplayValue("windowed", new[] { "fullscreen", "windowed", "borderless" }, -1) == "fullscreen", "Backward mode cycle failed.");
                Rectangle small = new Rectangle(-1024, 30, 1024, 700);
                Rectangle fit = FitDisplayWindow(new Size(3840, 2160), small, new Size(16, 39), new Rectangle(9999, -9999, 1, 1));
                CheckMenu(small.Contains(fit) && fit.Size == small.Size, "Oversized/off-screen window did not fit work area.");
                var saved = new Profile { Username = "DisplayTest", ProfileId = "display-test", DisplayMode = "borderless",
                    DisplayResolution = "1600x900", DisplayDevice = "test-device" };
                saved.Save();
                var loaded = Profile.LoadById(saved.ProfileId);
                CheckMenu(loaded.DisplayMode == saved.DisplayMode && loaded.DisplayResolution == saved.DisplayResolution &&
                    loaded.DisplayDevice == saved.DisplayDevice, "Display settings did not persist across restart.");
                var copied = new Profile(); copied.CopyFrom(loaded);
                CheckMenu(copied.DisplayMode == loaded.DisplayMode && copied.DisplayResolution == loaded.DisplayResolution &&
                    copied.DisplayDevice == loaded.DisplayDevice, "Profile switch lost display preferences.");

                using (var form = new GameForm(true, new Profile { Username = "DisplayWindow", ProfileId = "display-window" })) {
                    form.profile.DisplayDevice = "removed-monitor";
                    CheckMenu(form.SelectedDisplay().DeviceName == Screen.PrimaryScreen.DeviceName, "Removed monitor has no safe fallback.");
                    form.profile.DisplayMode = "windowed";
                    form.profile.DisplayResolution = "960x540";
                    form.ApplyDisplaySettings(false);
                    CheckMenu(form.FormBorderStyle == FormBorderStyle.Sizable && form.WindowState == FormWindowState.Normal,
                        "Windowed mode did not create a resizable window.");
                    CheckMenu(form.ClientSize == new Size(960, 540) && form.SelectedDisplay().WorkingArea.Contains(form.Bounds),
                        "Window client resolution or placement is incorrect.");
                    Rectangle windowBounds = form.Bounds;
                    form.ToggleSavedFullscreen();
                    CheckMenu(form.FormBorderStyle == FormBorderStyle.None && form.Bounds == form.SelectedDisplay().Bounds,
                        "Fullscreen did not cover selected monitor.");
                    form.ToggleSavedFullscreen();
                    CheckMenu(form.FormBorderStyle == FormBorderStyle.Sizable && form.Bounds == windowBounds,
                        "F11 did not restore prior window bounds: expected=" + windowBounds + "; actual=" + form.Bounds
                        + "; client=" + form.ClientSize + "; stored=" + form.profile.DisplayResolution);
                    form.profile.DisplayMode = "borderless";
                    form.ApplyDisplaySettings(false);
                    CheckMenu(form.FormBorderStyle == FormBorderStyle.None && form.ClientSize == new Size(960, 540),
                        "Borderless window ignores chosen resolution.");
                    form.profile.DisplayResolution = "3840x2160";
                    form.ApplyDisplaySettings(false);
                    CheckMenu(form.SelectedDisplay().WorkingArea.Contains(form.Bounds), "Large borderless window escaped monitor.");

                    form.menuPage = NativeMenuPage.Settings;
                    form.menuIndex = Array.FindIndex(form.MenuItems(), delegate(string item) { return item.StartsWith("Display Mode:"); });
                    string initial = form.profile.DisplayMode;
                    form.AdjustSelectedMenuValue(-1); form.AdjustSelectedMenuValue(1);
                    CheckMenu(form.profile.DisplayMode == initial, "Controller/keyboard display cycle is not reversible.");
                    string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics", "display_" + NativeServerClient.ProtocolVersion, ClientEdition);
                    Directory.CreateDirectory(output);
                    form.CaptureMenuFrame().Save(Path.Combine(output, "display_settings.png"));
                    form.menuIndex = Array.FindIndex(form.MenuItems(), delegate(string item) { return item.StartsWith("Display Resolution:"); });
                    form.AdjustSelectedMenuValue(1);
                    CheckMenu(form.profile.DisplayMode != "fullscreen", "Explicit resolution failed to leave desktop fullscreen.");

                    form.ClientSize = new Size(1000, 600);
                    form.RememberDisplayWindow();
                    CheckMenu(Profile.LoadById(form.profile.ProfileId).DisplayResolution == "1000x600", "User-resized window was not saved.");
                    form.CalculateGameRect();
                    Rectangle gameArea = form.gameRect;
                    CheckMenu(gameArea.Width > 0 && gameArea.Height > 0 &&
                        form.ClientRectangle.Contains(gameArea), "Resized game rectangle invalid.");
                    CheckMenu(form.RenderWidth == BaseRenderWidth && form.RenderHeight == BaseRenderHeight,
                        "Output resolution changed gameplay camera/input coordinates.");
                    form.frame.Dispose(); form.splitViewFrame.Dispose(); form.assets.Dispose();
                    form.audio.Dispose(); form.socketClient.Dispose(); form.timer.Dispose();
                    form.performance.Dispose(); form.drawCache.Dispose();
                    form.DisposeCaptureWindowFrames();
                }
                Console.WriteLine("Display settings PASS: persistent profiles, mode/resolution/monitor fallback, work-area clamping, F11 restore, reversible menu controls and stable render/input coordinates.");
            } finally { Profile.TestDataDirectory = previous; }
        }
    }
}
