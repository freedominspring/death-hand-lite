using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace DeadSignalNative
{
    internal static class ReleaseExperienceTests
    {
#if RELEASE_EXPERIENCE_FIXTURES && !RELEASE_EXPERIENCE_AUDIO_FIXTURES
        private static void Main() { Run(); }
#endif
        internal static void Run()
        {
            Preferences();
            Persistence();
            ProfileIsolation();
            AudioContext();
            Mixer();
            Subtitles();
            Flow();
            Console.WriteLine("Release experience PASS: pure preferences, line persistence, per-profile consent, mixer, PCM, subtitle and focus-flow fixtures; no profile files or GPU.");
        }

        private static void Preferences()
        {
            Profile profile = new Profile();
            Require(profile.MasterVolume == 1000 && profile.EffectsVolume == 1000 && profile.VoiceVolume == 1000, "Audio defaults changed.");
            Require(profile.TextScale == 1.0 && profile.GuardSubtitles && profile.ControllerHints, "Readable defaults missing.");
            Require(!profile.DiagnosticSharing && !profile.CanShareReleaseDiagnostics && !profile.ReleaseConnectionNoticeSeen, "Diagnostics not opt-in.");
            Require(!profile.ReduceMotion && !profile.ReduceScreenShake && profile.ReleaseShakeMultiplier == 1.0, "Default motion changed.");
            profile.MasterVolume = -42; profile.EffectsVolume = int.MaxValue; profile.VoiceVolume = int.MinValue; profile.TextScale = double.NaN;
            profile.NormalizeReleasePreferences();
            Require(profile.MasterVolume == 0 && profile.EffectsVolume == 1000 && profile.VoiceVolume == 0 && profile.TextScale == 1, "Corrupt values escaped bounds.");
            foreach (double value in new[] { double.NegativeInfinity, double.PositiveInfinity, double.NaN })
            {
                profile.TextScale = value; Require(profile.ReleaseTextScale == 1, "Non-finite text size accepted.");
            }
            profile.TextScale = 500; Require(profile.ReleaseTextScale == 1.35, "Oversized text not bounded.");
            profile.TextScale = -2; Require(profile.ReleaseTextScale == 1, "Text became unreadably small.");
            profile.TextScale = 1.13; Require(profile.ReleaseTextScale == 1.15, "Text scale is not a stable cache-friendly step.");
            profile.ReduceScreenShake = true;
            Require(profile.ReleaseShakeMultiplier == 0 && profile.ReleaseMotionMultiplier == 1, "Shake preference modified unrelated motion.");
            profile.ReduceScreenShake = false; profile.ReduceMotion = true;
            Require(profile.ReleaseShakeMultiplier == 0 && profile.ReleaseMotionMultiplier == 0, "Reduced motion allowed screen shake.");
        }

        private static void Persistence()
        {
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Profile original = new Profile {
                    MasterVolume = 400, EffectsVolume = 200, VoiceVolume = 800, TextScale = 1.25,
                    ReduceScreenShake = true, ReduceMotion = true, GuardSubtitles = false,
                    ControllerHints = false, DiagnosticSharing = true,
                    ReleaseQuickStartSeen = true, ReleaseConnectionNoticeSeen = true
                };
                List<string> lines = new List<string>();
                original.WriteReleasePreferenceLines(lines);
                Require(lines.Count == 11 && lines.Contains("TextScale=1.25"), "Persistence uses machine culture or unexpected fields.");
                Profile restored = Restore(lines);
                Compare(original, restored);
                foreach (string line in lines)
                {
                    Require(!line.Contains("\n") && !line.Contains("\r"), "Preference injected an extra profile line.");
                    Require(line.IndexOf("password", StringComparison.OrdinalIgnoreCase) < 0 &&
                        line.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0 &&
                        line.IndexOf("username", StringComparison.OrdinalIgnoreCase) < 0, "Preference writer serialized credentials or identity.");
                }
                Require(!restored.LoadReleasePreference("Token", "never-write-this") && !restored.LoadReleasePreference("Username", "private"), "Sidecar parsed authentication fields.");
                Require(restored.LoadReleasePreference("MasterVolume", "garbage") && restored.MasterVolume == 1000, "Bad numeric field poisoned a profile.");
                restored.LoadReleasePreference("EffectsVolume", "-99"); restored.LoadReleasePreference("VoiceVolume", "20000");
                Require(restored.EffectsVolume == 0 && restored.VoiceVolume == 1000, "Loaded audio not clamped.");
                restored.LoadReleasePreference("TextScale", "NaN"); Require(restored.TextScale == 1, "Loaded NaN not repaired.");
                restored.LoadReleasePreference("TextScale", "1,25"); Require(restored.TextScale == 1, "Localized field accepted.");
                restored.LoadReleasePreference("DiagnosticSharing", "yes"); Require(!restored.DiagnosticSharing, "Malformed consent did not fail closed.");
                restored.LoadReleasePreference("GuardSubtitles", "broken"); Require(restored.GuardSubtitles, "Corrupt captions field disabled readable defaults.");
                Profile legacy = Restore(new List<string>());
                Require(!legacy.ReleaseQuickStartSeen && !legacy.CanShareReleaseDiagnostics, "Missing fields do not have safe first-run defaults.");
            }
            finally { Thread.CurrentThread.CurrentCulture = previous; }
        }

        private static void ProfileIsolation()
        {
            Profile first = new Profile { MasterVolume = 300, EffectsVolume = 500, VoiceVolume = 100, TextScale = 1.35, ReduceMotion = true, ReleaseQuickStartSeen = true };
            first.SetReleaseDiagnosticConsent(true);
            Profile second = new Profile { MasterVolume = 800, TextScale = 1.05, ReduceScreenShake = true };
            second.SetReleaseDiagnosticConsent(false);
            List<string> firstLines = new List<string>(), secondLines = new List<string>();
            first.WriteReleasePreferenceLines(firstLines); second.WriteReleasePreferenceLines(secondLines);
            Profile active = new Profile();
            active.CopyReleasePreferences(first);
            Require(active.CanShareReleaseDiagnostics && active.MasterVolume == 300 && active.ReleaseQuickStartSeen, "First profile not copied.");
            active.CopyReleasePreferences(second);
            Require(!active.CanShareReleaseDiagnostics && active.MasterVolume == 800 && !active.ReleaseQuickStartSeen && !active.ReduceMotion, "First profile leaked into second.");
            active.EffectsVolume = 0;
            Require(second.EffectsVolume == 1000 && first.EffectsVolume == 500, "Profiles share mutable preferences.");
            active.CopyReleasePreferences(Restore(firstLines)); Compare(first, active);
            active.CopyReleasePreferences(Restore(secondLines)); Compare(second, active);
            active.CopyReleasePreferences(active); Compare(second, active);
            active.CopyReleasePreferences(null); Compare(second, active);
            Profile unacknowledged = new Profile { DiagnosticSharing = true };
            Require(!unacknowledged.CanShareReleaseDiagnostics, "Sharing without acknowledged notice.");
            unacknowledged.SetReleaseDiagnosticConsent(false);
            Require(unacknowledged.ReleaseConnectionNoticeSeen && !unacknowledged.CanShareReleaseDiagnostics, "Decline not remembered.");
            unacknowledged.SetReleaseDiagnosticConsent(true);
            Require(unacknowledged.CanShareReleaseDiagnostics, "Explicit acceptance ineffective.");
            unacknowledged.LoadReleasePreference("ReleaseConnectionNoticeSeen", "broken");
            Require(!unacknowledged.CanShareReleaseDiagnostics, "Corrupt notice permits transmission.");
        }

        private static void Mixer()
        {
            int packed = ReleaseAudioMix.Pack(500, 200, 800);
            Require(ReleaseAudioMix.Mix(1000, packed, false) == 100 && ReleaseAudioMix.Mix(1000, packed, true) == 400, "Channels not independent.");
            Require(ReleaseAudioMix.Mix(850, ReleaseAudioMix.Pack(1000, 1000, 1000), false) == 850, "Legacy nominal volume changed.");
            Require(ReleaseAudioMix.Mix(1000, ReleaseAudioMix.Pack(0, 1000, 1000), true) == 0, "Master mute bypassed.");
            Require(ReleaseAudioMix.Mix(1000, ReleaseAudioMix.Pack(1000, 0, 1000), false) == 0, "Effect layer boost bypassed mute.");
            Require(ReleaseAudioMix.Mix(1000, ReleaseAudioMix.Pack(1000, 1000, 0), true) == 0, "Voice mute bypassed.");
            Require(ReleaseAudioMix.Mix(-1, packed, false) == 0, "Negative nominal volume accepted.");
            byte[] pcm = { 0, 128, 255, 127, 0, 0, 1, 0, 255, 255 };
            byte[] before = (byte[])pcm.Clone();
            Require(ReleaseAudioMix.ScalePcm16(pcm, 0, 1000) == short.MinValue && ReleaseAudioMix.ScalePcm16(pcm, 2, 1000) == short.MaxValue, "PCM sign or endianness lost.");
            Require(ReleaseAudioMix.ScalePcm16(pcm, 0, 500) == -16384 && ReleaseAudioMix.ScalePcm16(pcm, 2, 500) == 16383, "PCM volume wrong.");
            Require(ReleaseAudioMix.ScalePcm16(pcm, 8, 1000) == -1 && ReleaseAudioMix.ScalePcm16(pcm, 2, 0) == 0, "PCM near zero or mute wrong.");
            for (int i = 0; i < pcm.Length; i++) Require(pcm[i] == before[i], "Network packet mutated.");
            for (int master = 0; master <= 1000; master += 25)
            for (int effects = 0; effects <= 1000; effects += 50)
            for (int voice = 0; voice <= 1000; voice += 100)
            {
                int mix = ReleaseAudioMix.Pack(master, effects, voice);
                int effectValue = ReleaseAudioMix.Mix(1000, mix, false), voiceValue = ReleaseAudioMix.Mix(1000, mix, true);
                Require(effectValue <= master && voiceValue <= master && effectValue >= 0 && voiceValue >= 0, "Gain escaped master bounds.");
                Require(effectValue == (master * effects + 500) / 1000 && voiceValue == (master * voice + 500) / 1000, "Packing corrupted a channel.");
            }
            Require(ReleaseAudioMix.Gain(ReleaseAudioMix.Pack(int.MaxValue, int.MinValue, int.MaxValue), false) == 0, "Invalid packed gain not clamped.");
        }

        private static void AudioContext()
        {
            Profile value = new Profile();
            object audio = new object(), voice = new object();
            ReleaseAudioContextState context = new ReleaseAudioContextState();
            ReleaseContextChanges first = context.Update(value, "first", audio, voice);
            Require((first & ReleaseContextChanges.Subtitles) != 0 && (first & ReleaseContextChanges.Toast) != 0, "Initial profile context not reset.");
            for (int i = 0; i < 100000; i++)
                Require(context.Update(value, "first", audio, voice) == ReleaseContextChanges.None, "Unchanged frame reset captions/toast or touched devices.");
            value.EffectsVolume = 300;
            Require(context.Update(value, "first", audio, voice) == ReleaseContextChanges.AudioMix, "Effect gain reset another channel or caption.");
            value.MasterVolume = 500;
            Require(context.Update(value, "first", audio, voice) == (ReleaseContextChanges.AudioMix | ReleaseContextChanges.VoiceMix), "Master change did not affect both channels.");
            value.GuardSubtitles = false;
            Require(context.Update(value, "first", audio, voice) == ReleaseContextChanges.Subtitles, "Caption toggle changed unrelated state.");
            Require((context.Update(value, "second", audio, voice) & ReleaseContextChanges.Toast) != 0, "Copy-into-same-profile switch retained onboarding state.");
            Require((context.Update(value, "second", new object(), voice) & ReleaseContextChanges.AudioBinding) != 0, "Recreated audio not rebound.");
        }

        private static void Subtitles()
        {
            Require(ReleaseGuardSubtitles.Caption("voice_guard_flank_left").Contains("left flank"), "Useful tactical cue missing.");
            Require(ReleaseGuardSubtitles.Caption("guard_alert_01") == "[Guard alert]" &&
                ReleaseGuardSubtitles.Caption("guard_alert_4") == "[Guard alert]", "Existing variants not recognized.");
            Require(ReleaseGuardSubtitles.Caption("guard_death") == "[Guard collapse]" && !ReleaseGuardSubtitles.IsVoice("guard_death") &&
                !ReleaseGuardSubtitles.IsVoice("guard_damage"), "Combat effects incorrectly became spoken voice.");
            foreach (string unknown in new[] { "", "guard_alert_99", "guard_alert_05", "guard_attack_1", "guard_reinforce_1", "guard_alert_1x", "guard_alert_-1", "voice_guard_invented", "guard_quarters_roomtone", "guard_quarters_alarm_short", "distant_alarm_bell", "pistol" })
                Require(ReleaseGuardSubtitles.Caption(unknown).Length == 0 && !ReleaseGuardSubtitles.IsVoice(unknown), "Invented speech cue: " + unknown);
            Require(ReleaseGuardSubtitles.Caption(null).Length == 0, "Null cue not safe.");
            ReleaseSubtitleBuffer buffer = new ReleaseSubtitleBuffer();
            long now = 100 * TimeSpan.TicksPerSecond;
            buffer.Reset(true);
            buffer.Publish("voice_guard_reload", now);
            Require(buffer.Read(now) == "[Guard reloading]", "Subtitle unavailable.");
            buffer.Publish("pistol", now + 1);
            Require(buffer.Read(now) == "[Guard reloading]", "Effect overwrote voice cue.");
            buffer.Publish("voice_guard_reload", now + TimeSpan.TicksPerMillisecond * 20);
            Require(buffer.Read(now + ReleaseSubtitleBuffer.DurationTicks).Length == 0, "Duplicate cue prolonged subtitle.");
            buffer.Publish("voice_guard_take_cover", now + ReleaseSubtitleBuffer.DurationTicks);
            Require(buffer.Read(now + ReleaseSubtitleBuffer.DurationTicks).Contains("cover"), "New cue not shown.");
            buffer.Reset(false); buffer.Publish("guard_alert_01", now);
            Require(buffer.Read(now).Length == 0, "Disabled captions shown.");
            buffer.Reset(true);
            Require(buffer.Read(now).Length == 0, "Caption leaked across profile change.");
            Exception failure = null;
            Thread producer = new Thread(delegate()
            {
                try { for (int i = 0; i < 10000; i++) buffer.Publish("guard_alert_01", now + i); }
                catch (Exception error) { failure = error; }
            });
            producer.Start();
            for (int i = 0; i < 10000; i++) { buffer.Read(now + i); if (i % 100 == 0) buffer.Reset(true); }
            Require(producer.Join(3000) && failure == null, "Worker/UI subtitle handoff failed.");
            buffer.Reset(true); Require(buffer.Read(now).Length == 0, "Final reset retains caption.");
        }

        private static void Flow()
        {
            Profile profile = new Profile();
            Require(ReleaseHelpFlow.OfferFirstRun(profile, false) && !ReleaseHelpFlow.OfferFirstRun(profile, true), "First-run page stole gameplay focus.");
            Require(ReleaseHelpFlow.NeedsConnectionNotice(profile), "First connection notice missing.");
            ReleaseHelpFlow flow = new ReleaseHelpFlow();
            Require(!flow.OpenAt(0, true) && !flow.Open, "Gameplay implicitly opened a modal.");
            Require(!flow.Handle(ReleaseHelpCommand.Accept) && !flow.Handle(ReleaseHelpCommand.Next), "Closed help consumed input.");
            Require(flow.OpenAt(-99, false) && flow.Page == 0, "Page lower bound wrong.");
            flow.Handle(ReleaseHelpCommand.Previous); Require(flow.Page == 0, "Page wrapped below start.");
            for (int i = 0; i < 20; i++) flow.Handle(ReleaseHelpCommand.Next);
            Require(flow.Page == ReleaseHelpContent.PageCount - 1, "Page upper bound wrong.");
            flow.Handle(ReleaseHelpCommand.Close); Require(!flow.Open && !flow.Handle(ReleaseHelpCommand.Accept), "Closing help left input captured.");
            Require(flow.OpenAt(500, false) && flow.Page == ReleaseHelpContent.SupportPage, "Invalid page not bounded.");
            Require(ReleaseHelpContent.Pages.Length == ReleaseHelpContent.PageCount && ReleaseHelpContent.Titles.Length == ReleaseHelpContent.PageCount, "Missing help page.");
            foreach (ReleaseHelpRow[] page in ReleaseHelpContent.Pages)
            foreach (ReleaseHelpRow row in page) Require(row.Title.Length > 0 && row.Detail.Length > 0, "Unreadable empty help row.");
            Require(ReleaseHelpContent.Pages[3][0].Detail.Contains("not an economy-eligible") &&
                ReleaseHelpContent.Pages[ReleaseHelpContent.SupportPage][0].Detail.Contains("experimental"), "Offline/economy/SMP distinction lost.");
            profile.ReleaseQuickStartSeen = true; profile.SetReleaseDiagnosticConsent(false);
            Require(!ReleaseHelpFlow.OfferFirstRun(profile, false) && !ReleaseHelpFlow.NeedsConnectionNotice(profile), "Acknowledged notices repeat.");
            Require(!ReleaseHelpFlow.OfferFirstRun(null, false) && !ReleaseHelpFlow.NeedsConnectionNotice(null), "Null flow not safe.");
        }

        private static Profile Restore(List<string> lines)
        {
            Profile result = new Profile();
            foreach (string line in lines)
            {
                int separator = line.IndexOf('=');
                Require(separator > 0 && result.LoadReleasePreference(line.Substring(0, separator), line.Substring(separator + 1)), "Unknown saved preference.");
            }
            return result;
        }

        private static void Compare(Profile a, Profile b)
        {
            List<string> left = new List<string>(), right = new List<string>();
            a.WriteReleasePreferenceLines(left); b.WriteReleasePreferenceLines(right);
            Require(left.Count == right.Count, "Preference count changed.");
            for (int i = 0; i < left.Count; i++) Require(left[i] == right[i], "Preference round trip changed: " + left[i]);
        }

        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}

