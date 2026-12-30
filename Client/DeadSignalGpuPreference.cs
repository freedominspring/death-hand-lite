using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeadSignalNative
{
    internal static class DeadSignalGpuPreference
    {
        private const string UserGpuPreferencesPath = @"Software\Microsoft\DirectX\UserGpuPreferences";

        public static void ApplyHighPerformancePreference()
        {
            try
            {
                string exePath = Application.ExecutablePath;
                if (string.IsNullOrEmpty(exePath)) return;

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UserGpuPreferencesPath))
                {
                    if (key == null) return;
                    string existing = Convert.ToString(key.GetValue(exePath, "")) ?? "";
                    string updated = UpsertHighPerformancePreference(existing);
                    if (!string.Equals(existing, updated, StringComparison.Ordinal))
                    {
                        key.SetValue(exePath, updated, RegistryValueKind.String);
                    }
                }
            }
            catch
            {
                // GPU preference is best-effort; rendering still works if Windows refuses the write.
            }
        }

        private static string UpsertHighPerformancePreference(string existing)
        {
            string[] rawParts = (existing ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> parts = new List<string>();
            bool wroteGpuPreference = false;

            for (int i = 0; i < rawParts.Length; i++)
            {
                string part = rawParts[i].Trim();
                if (part.Length == 0) continue;
                if (part.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase))
                {
                    if (!wroteGpuPreference)
                    {
                        parts.Add("GpuPreference=2");
                        wroteGpuPreference = true;
                    }
                    continue;
                }
                parts.Add(part);
            }

            if (!wroteGpuPreference) parts.Add("GpuPreference=2");

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0) builder.Append(';');
                builder.Append(parts[i]);
            }
            builder.Append(';');
            return builder.ToString();
        }
    }
}
