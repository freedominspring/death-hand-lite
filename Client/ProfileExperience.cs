using System;

namespace DeadSignalNative
{
    internal sealed partial class Profile
    {
        private readonly object experiencePreviewLock = new object();
        private bool experiencePreviewActive;
        private string experiencePreviewRunId = "";
        private int experiencePreviewBase;
        private int experiencePreviewGain;

        // Live HUD progress is provisional; TotalXp remains the saved server/offline total.
        public int DisplayTotalXp
        {
            get { lock (experiencePreviewLock) return experiencePreviewActive ? SaturatingXp(experiencePreviewBase, experiencePreviewGain) : Math.Max(0, TotalXp); }
        }

        public int DisplayLevel { get { return LevelFromXp(DisplayTotalXp); } }

        public void BeginExperiencePreview(string runId, bool enabled = true)
        {
            lock (experiencePreviewLock)
            {
                experiencePreviewActive = enabled;
                experiencePreviewRunId = runId ?? "";
                experiencePreviewBase = Math.Max(0, TotalXp);
                experiencePreviewGain = 0;
            }
        }

        public void AddExperiencePreview(int amount)
        {
            lock (experiencePreviewLock)
            {
                if (experiencePreviewActive) experiencePreviewGain = SaturatingXp(experiencePreviewGain, amount);
                else
                {
                    // Preserve existing independent local/split-profile progression outside an online run.
                    TotalXp = SaturatingXp(TotalXp, amount);
                    Level = LevelFromXp(TotalXp);
                }
            }
        }

        public void EndExperiencePreview(string runId)
        {
            lock (experiencePreviewLock)
            {
                if (!experiencePreviewActive || experiencePreviewRunId != (runId ?? "")) return;
                experiencePreviewActive = false;
                experiencePreviewGain = 0;
                experiencePreviewRunId = "";
                Level = LevelFromXp(TotalXp);
            }
        }

        private static int SaturatingXp(int baseline, int gain)
        {
            return (int)Math.Min(int.MaxValue, (long)Math.Max(0, baseline) + Math.Max(0, gain));
        }
    }
}
