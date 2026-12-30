using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class Profile
    {
        public string DisplayMode = "fullscreen";
        public string DisplayResolution = "1280x720";
        public string DisplayDevice = "";

        internal static string NormalizeDisplayMode(string value)
        {
            value = (value ?? "").Trim().ToLowerInvariant();
            return value == "windowed" || value == "borderless" ? value : "fullscreen";
        }

        internal static Size DisplayResolutionSize(string value)
        {
            string[] parts = (value ?? "").ToLowerInvariant().Split('x');
            int w, h;
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out w) ||
                !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out h) ||
                w < 640 || w > 7680 || h < 360 || h > 4320) return new Size(1280, 720);
            return new Size(w, h);
        }

        internal static string NormalizeDisplayResolution(string value)
        {
            Size size = DisplayResolutionSize(value);
            return size.Width.ToString(CultureInfo.InvariantCulture) + "x" + size.Height.ToString(CultureInfo.InvariantCulture);
        }

        internal static string DisplayModeLabel(string value)
        {
            switch (NormalizeDisplayMode(value)) {
                case "windowed": return "Windowed";
                case "borderless": return "Borderless Window";
                default: return "Fullscreen (Borderless)";
            }
        }

        internal static string CycleDisplayValue(string current, string[] options, int direction)
        {
            int index = Array.IndexOf(options, current);
            if (index < 0) return options[direction < 0 ? options.Length - 1 : 0];
            return options[(index + (direction < 0 ? options.Length - 1 : 1)) % options.Length];
        }
    }

    internal sealed partial class GameForm
    {
        private bool applyingDisplaySettings;
        private Rectangle rememberedWindowBounds;

        private Screen SelectedDisplay()
        {
            foreach (Screen screen in Screen.AllScreens)
                if (string.Equals(screen.DeviceName, profile.DisplayDevice, StringComparison.OrdinalIgnoreCase)) return screen;
            return Screen.PrimaryScreen ?? Screen.FromControl(this);
        }

        private string DisplayDeviceLabel()
        {
            Screen selected = SelectedDisplay();
            Screen[] screens = Screen.AllScreens;
            int index = Array.IndexOf(screens, selected);
            return (Math.Max(0, index) + 1).ToString(CultureInfo.InvariantCulture) + " / " +
                screens.Length.ToString(CultureInfo.InvariantCulture) + " - " +
                selected.Bounds.Width + " x " + selected.Bounds.Height;
        }

        private string DisplayResolutionLabel()
        {
            Size size = profile.DisplayMode == "fullscreen" ? SelectedDisplay().Bounds.Size :
                Profile.DisplayResolutionSize(profile.DisplayResolution);
            return size.Width + " x " + size.Height + (profile.DisplayMode == "fullscreen" ? " (Desktop)" : "");
        }

        // Never change the operating system's display mode. Clamp windows to the selected
        // work area so title bars and settings remain reachable on small or removed monitors.
        internal static Rectangle FitDisplayWindow(Size requestedClient, Rectangle workArea, Size chrome, Rectangle previous)
        {
            int w = Math.Min(Math.Max(1, workArea.Width), Math.Max(1, requestedClient.Width + chrome.Width));
            int h = Math.Min(Math.Max(1, workArea.Height), Math.Max(1, requestedClient.Height + chrome.Height));
            int x = previous.IsEmpty ? workArea.Left + (workArea.Width - w) / 2 : previous.X;
            int y = previous.IsEmpty ? workArea.Top + (workArea.Height - h) / 2 : previous.Y;
            return new Rectangle(Math.Max(workArea.Left, Math.Min(workArea.Right - w, x)),
                Math.Max(workArea.Top, Math.Min(workArea.Bottom - h, y)), w, h);
        }

        private void ApplyDisplaySettings(bool save)
        {
            if (profile == null || IsDisposed || applyingDisplaySettings) return;
            applyingDisplaySettings = true;
            try {
                profile.DisplayMode = Profile.NormalizeDisplayMode(profile.DisplayMode);
                profile.DisplayResolution = Profile.NormalizeDisplayResolution(profile.DisplayResolution);
                if (liteRustHosted)
                {
                    if (save) profile.Save();
                    return;
                }
                Screen screen = SelectedDisplay();
                profile.DisplayDevice = screen.DeviceName;
                ReleaseMouseLook();
                SuspendLayout();
                try {
                    WindowState = FormWindowState.Normal;
                    StartPosition = FormStartPosition.Manual;
                    FormBorderStyle = profile.DisplayMode == "windowed" ? FormBorderStyle.Sizable : FormBorderStyle.None;
                    if (profile.DisplayMode == "fullscreen") {
                        MinimumSize = Size.Empty;
                        Bounds = screen.Bounds;
                    } else {
                        MinimumSize = new Size(Math.Min(640, screen.WorkingArea.Width), Math.Min(360, screen.WorkingArea.Height));
                        Size requested = Profile.DisplayResolutionSize(profile.DisplayResolution);
                        Size outer = SizeFromClientSize(requested);
                        Size chrome = new Size(outer.Width - requested.Width, outer.Height - requested.Height);
                        Bounds = FitDisplayWindow(requested,
                            screen.WorkingArea, chrome, rememberedWindowBounds);
                        rememberedWindowBounds = Bounds;
                        profile.DisplayResolution = Profile.NormalizeDisplayResolution(ClientSize.Width + "x" + ClientSize.Height);
                    }
                } finally { ResumeLayout(true); }
                CalculateGameRect();
                if (save) profile.Save();
                if (IsMenuVisible()) EnterMenuMode();
                else if (running && !paused && !gameOver && ContainsFocus) CaptureMouseLook();
                Invalidate();
            } finally { applyingDisplaySettings = false; }
        }

        private void RememberDisplayWindow()
        {
            if (applyingDisplaySettings || profile == null || profile.DisplayMode == "fullscreen" ||
                WindowState != FormWindowState.Normal) return;
            rememberedWindowBounds = Bounds;
            profile.DisplayResolution = Profile.NormalizeDisplayResolution(ClientSize.Width + "x" + ClientSize.Height);
            profile.DisplayDevice = Screen.FromControl(this).DeviceName;
            profile.Save();
        }

        private bool TryDisplayMenuAction(string item, int direction)
        {
            if (item.StartsWith("Display Mode:", StringComparison.Ordinal)) {
                if (profile.DisplayMode != "fullscreen") rememberedWindowBounds = Bounds;
                profile.DisplayMode = Profile.CycleDisplayValue(profile.DisplayMode,
                    new[] { "fullscreen", "windowed", "borderless" }, direction);
            } else if (item.StartsWith("Display Resolution:", StringComparison.Ordinal)) {
                string[] options = DisplayResolutionOptions(SelectedDisplay().WorkingArea);
                profile.DisplayResolution = Profile.CycleDisplayValue(profile.DisplayResolution, options, direction);
                // Selecting an explicit resolution from desktop fullscreen enters windowed mode.
                if (profile.DisplayMode == "fullscreen") profile.DisplayMode = "windowed";
            } else if (item.StartsWith("Display:", StringComparison.Ordinal)) {
                Screen[] screens = Screen.AllScreens;
                int index = Array.IndexOf(screens, SelectedDisplay());
                profile.DisplayDevice = screens[(Math.Max(0, index) + (direction < 0 ? screens.Length - 1 : 1)) % screens.Length].DeviceName;
                rememberedWindowBounds = Rectangle.Empty;
            } else return false;
            ApplyDisplaySettings(true);
            menuStatus = Profile.DisplayModeLabel(profile.DisplayMode) + " - " + DisplayResolutionLabel() + ".";
            return true;
        }

        internal static string[] DisplayResolutionOptions(Rectangle workArea)
        {
            var options = new System.Collections.Generic.List<string>();
            foreach (string option in new[] { "960x540", "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" }) {
                Size size = Profile.DisplayResolutionSize(option);
                // Leave space for window borders/title bar; fullscreen always uses desktop size.
                if (size.Width <= workArea.Width - 20 && size.Height <= workArea.Height - 60) options.Add(option);
            }
            if (options.Count == 0) options.Add("640x360");
            return options.ToArray();
        }

        private void ToggleSavedFullscreen()
        {
            if (profile.DisplayMode == "fullscreen") profile.DisplayMode = "windowed";
            else {
                RememberDisplayWindow();
                profile.DisplayMode = "fullscreen";
            }
            ApplyDisplaySettings(true);
        }
    }
}
