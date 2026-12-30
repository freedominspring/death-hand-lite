using System;
using System.Collections.Generic;
using System.Globalization;
#if !RELEASE_EXPERIENCE_FIXTURES || RELEASE_EXPERIENCE_DIALOG_FIXTURES
using System.Drawing;
using System.Windows.Forms;
#endif

namespace DeadSignalNative
{
    // .431 parent contract (no persistence outside the existing profile store):
    // Normalize: NormalizeReleasePreferences(); parser: if (LoadReleasePreference(key, val)) continue;
    // Writer: WriteReleasePreferenceLines(lines); CopyFrom: CopyReleasePreferences(other).
    // Menus: AppendReleaseSettingsItems(items), ExecuteReleaseSettingsAction(item[, direction]).
    // Direction 0 cycles numeric choices; -1/+1 clamp. Actions save only after an explicit change.
    // UpdateFrame/profile activation: SetReleaseAudioContext() is idempotent and never saves.
    // Modal polling: skip main input while ReleaseDialogOpen; dialogs consume button edges.
    // Help: ShowReleaseFirstRun(), ShowReleaseQuickStart(), ShowReleaseSupport(); gameplay gets only
    // QueueReleaseFirstRunToast(), with no input interception. Parent owns server-origin notices.
    // Final HUD overlay: DrawReleasePassiveOverlay(g, safeBounds) after cracks/damage and world
    // transform restore; exclude the bottom HUD strip. Include SMP and split HUD composite paths.
    // Render-only shake X/Y/roll use profile.ReleaseShakeMultiplier; optional bob/sway use
    // profile.ReleaseMotionMultiplier. Menu font hook uses profile.ReleaseTextScale (1.00..1.35).
    // Test entry points: ReleaseExperienceTests.Run(), ReleaseAudioMixTests.Run().
    internal sealed partial class Profile
    {
        public int MasterVolume = 1000;
        public int EffectsVolume = 1000;
        public int VoiceVolume = 1000;
        public double TextScale = 1.0;
        public bool ReduceScreenShake;
        public bool ReduceMotion;
        public bool GuardSubtitles = true;
        public bool ControllerHints = true;
        public bool DiagnosticSharing;
        public bool ReleaseQuickStartSeen;
        public bool ReleaseConnectionNoticeSeen;

        public bool CanShareReleaseDiagnostics { get { return DiagnosticSharing && ReleaseConnectionNoticeSeen; } }
        public double ReleaseShakeMultiplier { get { return ReduceScreenShake || ReduceMotion ? 0.0 : 1.0; } }
        public double ReleaseMotionMultiplier { get { return ReduceMotion ? 0.0 : 1.0; } }
        public double ReleaseTextScale { get { return ReleasePreferenceBounds.TextScale(TextScale); } }

        public void NormalizeReleasePreferences()
        {
            MasterVolume = ReleaseAudioMix.Clamp(MasterVolume);
            EffectsVolume = ReleaseAudioMix.Clamp(EffectsVolume);
            VoiceVolume = ReleaseAudioMix.Clamp(VoiceVolume);
            TextScale = ReleasePreferenceBounds.TextScale(TextScale);
        }

        // Called inside the parent's existing line parser, before its integer fallback.
        public bool LoadReleasePreference(string key, string value)
        {
            int number;
            double scale;
            switch (key)
            {
                case "MasterVolume": MasterVolume = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? ReleaseAudioMix.Clamp(number) : 1000; break;
                case "EffectsVolume": EffectsVolume = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? ReleaseAudioMix.Clamp(number) : 1000; break;
                case "VoiceVolume": VoiceVolume = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? ReleaseAudioMix.Clamp(number) : 1000; break;
                case "TextScale": TextScale = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out scale) ? ReleasePreferenceBounds.TextScale(scale) : 1.0; break;
                case "ReduceScreenShake": ReduceScreenShake = ReleaseBool(value, false); break;
                case "ReduceMotion": ReduceMotion = ReleaseBool(value, false); break;
                case "GuardSubtitles": GuardSubtitles = ReleaseBool(value, true); break;
                case "ControllerHints": ControllerHints = ReleaseBool(value, true); break;
                case "DiagnosticSharing": DiagnosticSharing = ReleaseBool(value, false); break;
                case "ReleaseQuickStartSeen": ReleaseQuickStartSeen = ReleaseBool(value, false); break;
                case "ReleaseConnectionNoticeSeen": ReleaseConnectionNoticeSeen = ReleaseBool(value, false); break;
                default: return false;
            }
            return true;
        }

        public void WriteReleasePreferenceLines(List<string> lines)
        {
            if (lines == null) throw new ArgumentNullException("lines");
            NormalizeReleasePreferences();
            lines.Add("MasterVolume=" + MasterVolume.ToString(CultureInfo.InvariantCulture));
            lines.Add("EffectsVolume=" + EffectsVolume.ToString(CultureInfo.InvariantCulture));
            lines.Add("VoiceVolume=" + VoiceVolume.ToString(CultureInfo.InvariantCulture));
            lines.Add("TextScale=" + TextScale.ToString("0.00", CultureInfo.InvariantCulture));
            lines.Add("ReduceScreenShake=" + ReleaseBoolText(ReduceScreenShake));
            lines.Add("ReduceMotion=" + ReleaseBoolText(ReduceMotion));
            lines.Add("GuardSubtitles=" + ReleaseBoolText(GuardSubtitles));
            lines.Add("ControllerHints=" + ReleaseBoolText(ControllerHints));
            lines.Add("DiagnosticSharing=" + ReleaseBoolText(DiagnosticSharing));
            lines.Add("ReleaseQuickStartSeen=" + ReleaseBoolText(ReleaseQuickStartSeen));
            lines.Add("ReleaseConnectionNoticeSeen=" + ReleaseBoolText(ReleaseConnectionNoticeSeen));
        }

        public void CopyReleasePreferences(Profile other)
        {
            if (other == null || ReferenceEquals(this, other)) return;
            MasterVolume = other.MasterVolume;
            EffectsVolume = other.EffectsVolume;
            VoiceVolume = other.VoiceVolume;
            TextScale = other.TextScale;
            ReduceScreenShake = other.ReduceScreenShake;
            ReduceMotion = other.ReduceMotion;
            GuardSubtitles = other.GuardSubtitles;
            ControllerHints = other.ControllerHints;
            DiagnosticSharing = other.DiagnosticSharing;
            ReleaseQuickStartSeen = other.ReleaseQuickStartSeen;
            ReleaseConnectionNoticeSeen = other.ReleaseConnectionNoticeSeen;
            NormalizeReleasePreferences();
        }

        public void SetReleaseDiagnosticConsent(bool allow)
        {
            DiagnosticSharing = allow;
            ReleaseConnectionNoticeSeen = true;
        }

        private static bool ReleaseBool(string text, bool fallback)
        {
            bool value;
            return bool.TryParse(text, out value) ? value : fallback;
        }

        private static string ReleaseBoolText(bool value) { return value ? "true" : "false"; }
    }

    internal static class ReleasePreferenceBounds
    {
        internal const double MaximumTextScale = 1.35;
        internal static double TextScale(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 1.0;
            return Math.Max(1.0, Math.Min(MaximumTextScale, Math.Round(value * 20.0) / 20.0));
        }
    }

    internal static class ReleaseAudioMix
    {
        internal static int Clamp(int value) { return Math.Max(0, Math.Min(1000, value)); }
        // One volatile integer publishes all three channel gains together.
        internal static int Pack(int master, int effects, int voice)
        {
            return Clamp(master) | (Clamp(effects) << 10) | (Clamp(voice) << 20);
        }
        internal static int Gain(int packed, bool voice)
        {
            return ((packed & 1023) * ((packed >> (voice ? 20 : 10)) & 1023) + 500) / 1000;
        }
        internal static int Mix(int nominal, int packed, bool voice)
        {
            return (Clamp(nominal) * Gain(packed, voice) + 500) / 1000;
        }
        internal static short ScalePcm16(byte[] pcm, int offset, int gain)
        {
            short sample = unchecked((short)(pcm[offset] | (pcm[offset + 1] << 8)));
            return (short)((sample * Clamp(gain)) / 1000);
        }
    }

    internal static class ReleaseGuardSubtitles
    {
        // Keys match the sound-pack manifest / Colditz Audio templates, not invented dialogue.
        internal static string Caption(string sound)
        {
            if (sound == null) return "";
            switch (sound)
            {
                case "voice_guard_achtung": return "[Guard warning]";
                case "voice_guard_halt": return "[Guard orders a halt]";
                case "voice_guard_check_corridor": return "[Guard searching the corridor]";
                case "voice_guard_flank_left": return "[Guard calls for a left flank]";
                case "voice_guard_cover_door": return "[Guard covering the doorway]";
                case "voice_guard_take_cover": return "[Guard calls for cover]";
                case "voice_guard_reload": return "[Guard reloading]";
                case "voice_guard_lost_sight": return "[Guard lost sight of target]";
                case "voice_roof_searchlight": return "[Searchlight guard callout]";
                case "voice_officer_reinforce": return "[Officer calls reinforcements]";
                case "voice_officer_hold_gate": return "[Officer orders the gate held]";
                case "voice_officer_alarm": return "[Officer raises the alarm]";
                case "guard_alert": return "[Guard alert]";
                case "guard_damage": return "[Guard hit reaction]";
                case "guard_death": return "[Guard collapse]";
            }
            if (Numbered(sound, "guard_alert_", 4)) return "[Guard alert]";
            return "";
        }

        internal static bool IsVoice(string sound)
        {
            return sound != null && ((sound.StartsWith("voice_", StringComparison.Ordinal) && Caption(sound).Length != 0) ||
                sound == "guard_alert" || Numbered(sound, "guard_alert_", 4));
        }

        private static bool Numbered(string sound, string prefix, int maximum)
        {
            if (!sound.StartsWith(prefix, StringComparison.Ordinal)) return false;
            int length = sound.Length - prefix.Length;
            if (length < 1 || length > 2) return false;
            int value = 0;
            for (int i = prefix.Length; i < sound.Length; i++)
            {
                char c = sound[i];
                if (c < '0' || c > '9') return false;
                value = value * 10 + c - '0';
            }
            return value >= 1 && value <= maximum;
        }
    }

    internal sealed class ReleaseSubtitleBuffer
    {
        private readonly object sync = new object();
        private string current = "";
        private long expires;
        private long lastCue;
        private bool enabled;
        internal const long DurationTicks = TimeSpan.TicksPerSecond * 4;
        internal const long RepeatFloorTicks = TimeSpan.TicksPerSecond;

        internal void Reset(bool show)
        {
            lock (sync) { enabled = show; current = ""; expires = 0; lastCue = 0; }
        }
        internal void Publish(string sound, long now)
        {
            string caption = ReleaseGuardSubtitles.Caption(sound);
            if (caption.Length == 0) return;
            lock (sync)
            {
                if (!enabled || (caption == current && now - lastCue < RepeatFloorTicks)) return;
                current = caption; lastCue = now; expires = now + DurationTicks;
            }
        }
        internal string Read(long now)
        {
            lock (sync) return enabled && now < expires ? current : "";
        }
    }

    internal enum ReleaseHelpCommand { None, Previous, Next, ScrollUp, ScrollDown, FocusPrevious, FocusNext, Accept, Close }

    [Flags]
    internal enum ReleaseContextChanges { None = 0, AudioMix = 1, VoiceMix = 2, AudioBinding = 4, Subtitles = 8, Toast = 16 }

    internal sealed class ReleaseAudioContextState
    {
        private Profile previousProfile;
        private string previousIdentity;
        private object previousAudio, previousVoice;
        private int previousMix, previousVoiceGain;
        private bool previousSubtitles, initialized;

        internal ReleaseContextChanges Update(Profile value, string identity, object audio, object voice)
        {
            bool profileChanged = !initialized || !ReferenceEquals(previousProfile, value) ||
                !string.Equals(previousIdentity, identity, StringComparison.Ordinal);
            bool audioChanged = !initialized || !ReferenceEquals(previousAudio, audio);
            int mix = ReleaseAudioMix.Pack(value.MasterVolume, value.EffectsVolume, value.VoiceVolume);
            int voiceGain = ReleaseAudioMix.Gain(mix, true);
            ReleaseContextChanges changes = ReleaseContextChanges.None;
            if (profileChanged || audioChanged || previousMix != mix) changes |= ReleaseContextChanges.AudioMix;
            if (profileChanged || !ReferenceEquals(previousVoice, voice) || previousVoiceGain != voiceGain) changes |= ReleaseContextChanges.VoiceMix;
            if (audioChanged) changes |= ReleaseContextChanges.AudioBinding;
            if (profileChanged || previousSubtitles != value.GuardSubtitles) changes |= ReleaseContextChanges.Subtitles;
            if (profileChanged) changes |= ReleaseContextChanges.Toast;
            previousProfile = value; previousIdentity = identity; previousAudio = audio; previousVoice = voice;
            previousMix = mix; previousVoiceGain = voiceGain; previousSubtitles = value.GuardSubtitles; initialized = true;
            return changes;
        }
    }

    internal sealed class ReleaseHelpFlow
    {
        internal int Page { get; private set; }
        internal bool Open { get; private set; }
        internal bool OpenAt(int page, bool gameplayHasFocus)
        {
            if (gameplayHasFocus) return false;
            Page = Math.Max(0, Math.Min(ReleaseHelpContent.PageCount - 1, page)); Open = true; return true;
        }
        internal bool Handle(ReleaseHelpCommand command)
        {
            if (!Open || command == ReleaseHelpCommand.None) return false;
            if (command == ReleaseHelpCommand.Close) Open = false;
            else if (command == ReleaseHelpCommand.Previous) Page = Math.Max(0, Page - 1);
            else if (command == ReleaseHelpCommand.Next) Page = Math.Min(ReleaseHelpContent.PageCount - 1, Page + 1);
            return true;
        }
        internal static bool OfferFirstRun(Profile profile, bool gameplayHasFocus)
        {
            return profile != null && !profile.ReleaseQuickStartSeen && !gameplayHasFocus;
        }
        internal static bool NeedsConnectionNotice(Profile profile)
        {
            return profile != null && !profile.ReleaseConnectionNoticeSeen;
        }
    }

    internal sealed class ReleaseHelpRow
    {
        internal readonly string Action;
        internal readonly string Title;
        internal readonly string Detail;
        internal ReleaseHelpRow(string action, string title, string detail) { Action = action; Title = title; Detail = detail; }
    }

    internal static class ReleaseHelpContent
    {
        internal const int PageCount = 6;
        internal const int PrivacyPage = 4;
        internal const int SupportPage = 5;
        internal static readonly string[] Titles = { "Quick Start", "Movement & View", "Fight & Survive", "Progress & Hosts", "Comfort & Privacy", "Support & Known Issues" };
        internal static readonly ReleaseHelpRow[][] Pages = {
            new[] {
                new ReleaseHelpRow("move", "Start with Horde Survival", "Choose a profile, a map and a combat class. Survive waves, collect points and watch your health and ammunition."),
                new ReleaseHelpRow("interact", "Follow the nearby action prompt", "Open doors, restore power and buy supplies. Interaction range and point costs appear at the object."),
                new ReleaseHelpRow("reload", "Keep an escape route", "Reload between fights. Sprint away from a crowd and use cover instead of standing in a doorway."),
                new ReleaseHelpRow("pause", "Make it comfortable", "Pause for settings or these pages. Adjust sound, text size and motion before a longer session.")
            },
            new[] {
                new ReleaseHelpRow("move", "Move", "Use your four movement bindings or the left stick. These prompts follow the active profile's controls."),
                new ReleaseHelpRow("look", "Look", "Use the mouse or right stick to aim the view. Keyboard view bindings remain available in Edit Controls."),
                new ReleaseHelpRow("sprint", "Sprint", "Use sprint to reposition. Stay clear of corners when enemies surround you."),
                new ReleaseHelpRow("camera", "Change view", "Switch first-person / third-person view. Crouch, jump, prone and leaning are listed in Edit Controls.")
            },
            new[] {
                new ReleaseHelpRow("fire", "Fire / Aim", "Use the mouse buttons or controller triggers. Aim before firing and check your magazine."),
                new ReleaseHelpRow("reload", "Reload", "A reload uses reserve ammunition. An empty reserve needs a pickup, ammo purchase or another weapon."),
                new ReleaseHelpRow("interact", "Use / Buy", "Read the nearby object prompt before spending points. A tap and a hold can have different actions."),
                new ReleaseHelpRow("throwItem", "Throwable / Melee", "Throw the selected item; cycle throwables or use melee through your current controls.")
            },
            new[] {
                new ReleaseHelpRow("", "Private offline XP", "Local private/offline play has its own profile progression. It is not an economy-eligible server session."),
                new ReleaseHelpRow("", "Economy-eligible host", "Online rewards depend on the host's rules and accepted server results. Joining a host is not a guarantee of rewards."),
                new ReleaseHelpRow("", "During an online run", "Live XP can be provisional until the server accepts the result. Abandoned or rejected runs may not settle."),
                new ReleaseHelpRow("", "Separate profiles and editions", "Each profile owns its controls, comfort and privacy preferences. Native and Local installs remain independent.")
            },
            new[] {
                new ReleaseHelpRow("", "Sound", "Master affects effects and voices. Effects adjusts world sounds; Voice adjusts existing guard callouts and received voice chat."),
                new ReleaseHelpRow("", "Readable and steady", "Text size ranges from 100% to 135%. Reduced shake removes screen shake; reduced motion also removes optional view motion when supported."),
                new ReleaseHelpRow("", "Guard subtitles", "Descriptive captions identify existing guard clips, not an exact translation. They do not transcribe other players or create new voice audio."),
                new ReleaseHelpRow("", "Optional diagnostic sharing", "Sharing is OFF by default. You can change it per profile. Review logs before sending manually; never send passwords, tokens or a full profile file.")
            },
            new[] {
                new ReleaseHelpRow("", "Experimental Exploration SMP", "SMP is experimental. Rendering, world streaming and multiplayer behavior may change. Reconnect or return to the main menu if a session stops responding."),
                new ReleaseHelpRow("", "Connection / account trouble", "Check the host address, server code and edition/version. Use the account sign-in dialog. Never put a password into a support message or a profile file."),
                new ReleaseHelpRow("", "Voice / display trouble", "Check Windows input/output devices and Voice settings. If visuals fail, try a supported renderer and lower texture quality in Settings."),
                new ReleaseHelpRow("", "A useful support report", "Include version, edition, mode, renderer, steps and the error text. Remove usernames, machine names, addresses, tokens and private chat. Prefer a redacted excerpt over an entire log.")
            }
        };
    }

#if !RELEASE_EXPERIENCE_FIXTURES
    internal sealed partial class GameForm
    {
        private readonly ReleaseSubtitleBuffer releaseSubtitles = new ReleaseSubtitleBuffer();
        private readonly ReleaseAudioContextState releaseAudioContext = new ReleaseAudioContextState();
        private NativeAudio releaseCueAudio;
        private bool releaseDialogOpen;
        private long releaseToastExpires;
        private string releaseToastText = "";
        private bool releaseToastShown;

        // Parent hooks: apply after activate/copy/recreate; reset queues when sharing is turned off.
        private bool ReleaseDialogOpen { get { return releaseDialogOpen; } }
        private double ReleaseShakeMultiplier { get { return profile.ReleaseShakeMultiplier; } }
        private double ReleaseMotionMultiplier { get { return profile.ReleaseMotionMultiplier; } }
        private double ReleaseUiTextScale { get { return profile.ReleaseTextScale; } }
        private bool ReleaseDiagnosticSharingAllowed { get { return profile.CanShareReleaseDiagnostics; } }
        private bool ReleaseConnectionNoticeNeeded { get { return ReleaseHelpFlow.NeedsConnectionNotice(profile); } }

        private void SetReleaseAudioContext()
        {
            if (profile == null || audio == null) return;
            profile.NormalizeReleasePreferences();
            ReleaseContextChanges changes = releaseAudioContext.Update(profile, profile.ProfileId, audio, voice);
            if ((changes & ReleaseContextChanges.AudioMix) != 0) audio.SetMix(profile.MasterVolume, profile.EffectsVolume, profile.VoiceVolume);
            if ((changes & ReleaseContextChanges.VoiceMix) != 0 && voice != null) voice.SetPlaybackMix(profile.MasterVolume, profile.VoiceVolume);
            modernControllerHints = profile.ControllerHints;
            if ((changes & ReleaseContextChanges.AudioBinding) != 0)
            {
                if (releaseCueAudio != null) releaseCueAudio.SoundCue -= PublishReleaseSoundCue;
                releaseCueAudio = audio;
                releaseCueAudio.SoundCue += PublishReleaseSoundCue;
            }
            if ((changes & ReleaseContextChanges.Subtitles) != 0) releaseSubtitles.Reset(profile.GuardSubtitles);
            if ((changes & ReleaseContextChanges.Toast) != 0) { releaseToastExpires = 0; releaseToastShown = false; }
        }

        private void PublishReleaseSoundCue(string sound) { releaseSubtitles.Publish(sound, DateTime.UtcNow.Ticks); }
        private string ReleaseGuardSubtitle { get { return releaseSubtitles.Read(DateTime.UtcNow.Ticks); } }

        private void AppendReleaseSettingsItems(List<string> items)
        {
            if (items == null) throw new ArgumentNullException("items");
            items.Add("Master Volume: " + (ReleaseAudioMix.Clamp(profile.MasterVolume) / 10) + "%");
            items.Add("Effects Volume: " + (ReleaseAudioMix.Clamp(profile.EffectsVolume) / 10) + "%");
            items.Add("Voice Volume: " + (ReleaseAudioMix.Clamp(profile.VoiceVolume) / 10) + "%");
            items.Add("Reduce Screen Shake: " + (profile.ReduceScreenShake ? "On" : "Off"));
            items.Add("Reduce Motion: " + (profile.ReduceMotion ? "On" : "Off"));
            items.Add("Text Size: " + Math.Round(profile.ReleaseTextScale * 100) + "%");
            items.Add("Guard Subtitles: " + (profile.GuardSubtitles ? "On" : "Off"));
            items.Add("Controller Hints: " + (profile.ControllerHints ? "On" : "Off"));
            items.Add("Diagnostic Sharing: " + (profile.DiagnosticSharing ? "On" : "Off"));
            items.Add("How to Play");
            items.Add("Support / Known Issues");
        }

        // Enter/A cycles numeric values; parent left/right hooks can pass -1/+1 to clamp.
        private bool ExecuteReleaseSettingsAction(string item) { return ExecuteReleaseSettingsAction(item, 0); }
        private bool ExecuteReleaseSettingsAction(string item, int direction)
        {
            if (item == null) return false;
            if (item == "How to Play") { ShowReleaseQuickStart(); return true; }
            if (item == "Support / Known Issues") { ShowReleaseSupport(); return true; }
            if (item.StartsWith("Master Volume:", StringComparison.Ordinal)) profile.MasterVolume = StepReleaseVolume(profile.MasterVolume, direction);
            else if (item.StartsWith("Effects Volume:", StringComparison.Ordinal)) profile.EffectsVolume = StepReleaseVolume(profile.EffectsVolume, direction);
            else if (item.StartsWith("Voice Volume:", StringComparison.Ordinal)) profile.VoiceVolume = StepReleaseVolume(profile.VoiceVolume, direction);
            else if (item.StartsWith("Reduce Screen Shake:", StringComparison.Ordinal)) profile.ReduceScreenShake = !profile.ReduceScreenShake;
            else if (item.StartsWith("Reduce Motion:", StringComparison.Ordinal)) profile.ReduceMotion = !profile.ReduceMotion;
            else if (item.StartsWith("Text Size:", StringComparison.Ordinal))
            {
                double next = profile.ReleaseTextScale + (direction < 0 ? -0.05 : 0.05);
                profile.TextScale = direction == 0 && next > ReleasePreferenceBounds.MaximumTextScale + 0.001 ? 1.0 : ReleasePreferenceBounds.TextScale(next);
            }
            else if (item.StartsWith("Guard Subtitles:", StringComparison.Ordinal)) profile.GuardSubtitles = !profile.GuardSubtitles;
            else if (item.StartsWith("Controller Hints:", StringComparison.Ordinal)) profile.ControllerHints = !profile.ControllerHints;
            else if (item.StartsWith("Diagnostic Sharing:", StringComparison.Ordinal))
            {
                if (profile.DiagnosticSharing) profile.SetReleaseDiagnosticConsent(false);
                else { ShowReleaseConnectionNotice(true); return true; }
            }
            else return false;
            SetReleaseAudioContext();
            profile.Save();
            InvalidateMenuHitTargets();
            Invalidate();
            return true;
        }

        private static int StepReleaseVolume(int value, int direction)
        {
            value = ReleaseAudioMix.Clamp(value);
            if (direction == 0 && value == 1000) return 0;
            return ReleaseAudioMix.Clamp(value + (direction < 0 ? -100 : 100));
        }

        private bool ShowReleaseFirstRun()
        {
            if (!ReleaseHelpFlow.OfferFirstRun(profile, running && !paused)) return false;
            ShowReleaseQuickStart(); return true;
        }

        private void ShowReleaseQuickStart() { ShowReleaseHelp(0, false); }
        private void ShowReleaseSupport() { ShowReleaseHelp(ReleaseHelpContent.SupportPage, false); }
        private bool ShowReleaseConnectionNotice() { return ShowReleaseConnectionNotice(false); }
        private bool ShowReleaseConnectionNotice(bool explicitRequest)
        {
            if (!explicitRequest && !ReleaseConnectionNoticeNeeded) return ReleaseDiagnosticSharingAllowed;
            ShowReleaseHelp(ReleaseHelpContent.PrivacyPage, true);
            return ReleaseDiagnosticSharingAllowed;
        }

        private void ShowReleaseHelp(int page, bool consent)
        {
            if (releaseDialogOpen) return;
            if (running && !paused) { QueueReleaseFirstRunToast(); return; }
            releaseDialogOpen = true;
            try
            {
                using (ReleaseQuickStartDialog dialog = new ReleaseQuickStartDialog(profile.ReleaseTextScale, page, consent,
                    ReleaseHelpPrompt, DrawReleaseHelpArt, CreateReleaseDialogController()))
                {
                    DialogResult result = dialog.ShowDialog(this);
                    if (consent) profile.SetReleaseDiagnosticConsent(result == DialogResult.Yes);
                    else if (page == 0) profile.ReleaseQuickStartSeen = true;
                }
                SetReleaseAudioContext();
                profile.Save();
                InvalidateMenuHitTargets();
                Invalidate();
            }
            finally
            {
                releaseDialogOpen = false;
                // Do not replay the dialog's closing button in the main menu.
                NativeXInput.TryGetState(profile.ControllerSlot, out controllerState);
                previousControllerState = controllerState;
            }
        }

        private string ReleaseHelpPrompt(string action)
        {
            if (string.IsNullOrEmpty(action)) return "";
            if (ControllerUsable()) return action == "fire" ? ControllerPromptLabel("fire") + " / " + ControllerPromptLabel("aim") : ControllerPromptLabel(action);
            if (action == "move") return KeyLabel(profile.BindingFor("moveForward")) + "/" + KeyLabel(profile.BindingFor("moveLeft")) + "/" + KeyLabel(profile.BindingFor("moveBackward")) + "/" + KeyLabel(profile.BindingFor("moveRight"));
            if (action == "look") return "Mouse";
            if (action == "fire") return "Left mouse / " + PromptInputLabel("fire");
            return PromptInputLabel(action);
        }

        private void DrawReleaseHelpArt(Graphics g, Rectangle rect, string action)
        {
            if (string.IsNullOrEmpty(action))
            {
                if (assets != null && assets.Has("playerWeaponSheet"))
                {
                    Bitmap sheet = assets["playerWeaponSheet"];
                    if (sheet != null) DrawPlayerSheetFrame(g, sheet, rect, PlayerWeaponSheetSource(sheet, profile.Character, 0, 1));
                }
                return;
            }
            bool defaultMovement = profile.BindingFor("moveForward") == Keys.W && profile.BindingFor("moveLeft") == Keys.A &&
                profile.BindingFor("moveBackward") == Keys.S && profile.BindingFor("moveRight") == Keys.D;
            string key = action == "move" && !ControllerUsable() ? (defaultMovement ? "input_keyboard_wasd" : KeyboardPromptAssetKey(profile.BindingFor("moveForward"))) :
                action == "look" && !ControllerUsable() ? "input_mouse_move" : PromptInputAssetKey(action);
            string label = action == "move" && !ControllerUsable() && !defaultMovement ? KeyLabel(profile.BindingFor("moveForward")) :
                action == "fire" && !ControllerUsable() ? PromptInputLabel("fire") : ReleaseHelpPrompt(action);
            DrawInputPromptIcon(g, rect, label, key, MenuFocus);
        }

        private Func<ReleaseHelpCommand> CreateReleaseDialogController()
        {
            NativeGamepadState initial;
            NativeXInput.TryGetState(profile.ControllerSlot, out initial);
            ushort previous = initial.Buttons;
            int previousAxis = ReleaseAxis(initial.LeftY);
            return delegate
            {
                NativeGamepadState state;
                if (!profile.ControllerEnabled || !NativeXInput.TryGetState(profile.ControllerSlot, out state))
                { previous = 0; previousAxis = 0; return ReleaseHelpCommand.None; }
                ushort pressed = (ushort)(state.Buttons & ~previous);
                previous = state.Buttons;
                int axis = ReleaseAxis(state.LeftY), moved = axis != previousAxis ? axis : 0;
                previousAxis = axis;
                if ((pressed & NativeXInput.B) != 0) return ReleaseHelpCommand.Close;
                if ((pressed & NativeXInput.LeftShoulder) != 0) return ReleaseHelpCommand.Previous;
                if ((pressed & NativeXInput.RightShoulder) != 0) return ReleaseHelpCommand.Next;
                if ((pressed & (NativeXInput.DPadLeft | NativeXInput.DPadUp)) != 0) return ReleaseHelpCommand.FocusPrevious;
                if ((pressed & (NativeXInput.DPadRight | NativeXInput.DPadDown)) != 0) return ReleaseHelpCommand.FocusNext;
                if ((pressed & NativeXInput.A) != 0) return ReleaseHelpCommand.Accept;
                if (moved > 0) return ReleaseHelpCommand.ScrollUp;
                if (moved < 0) return ReleaseHelpCommand.ScrollDown;
                return ReleaseHelpCommand.None;
            };
        }

        private static int ReleaseAxis(double value) { return value > 0.6 ? 1 : value < -0.6 ? -1 : 0; }

        // Passive overlay: no key handler, no modal, no focus or gameplay-state changes.
        private void QueueReleaseFirstRunToast()
        {
            if (profile.ReleaseQuickStartSeen || releaseToastShown) return;
            releaseToastShown = true;
            releaseToastText = "How to Play is in the pause menu.";
            releaseToastExpires = DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond * 8;
        }

        private void DrawReleasePassiveOverlay(Graphics g, Rectangle safeBounds)
        {
            if (safeBounds.Width < 180 || safeBounds.Height < 120) return;
            string caption = ReleaseGuardSubtitle;
            if (caption.Length != 0)
            {
                Rectangle rect = new Rectangle(safeBounds.X + 16, safeBounds.Bottom - 76, safeBounds.Width - 32, 56);
                DrawReleaseOverlayText(g, caption, rect, 11.5f);
            }
            if (DateTime.UtcNow.Ticks < releaseToastExpires && !paused && (caption.Length == 0 || safeBounds.Height >= 176))
            {
                Rectangle rect = new Rectangle(safeBounds.X + 16, safeBounds.Y + 16, Math.Min(520, safeBounds.Width - 32), 62);
                DrawReleaseOverlayText(g, releaseToastText, rect, 10.5f);
            }
        }

        private void DrawReleaseOverlayText(Graphics g, string text, Rectangle rect, float size)
        {
            g.FillRectangle(drawCache.Brush(Color.FromArgb(230, 16, 19, 22)), rect);
            StringFormat format = drawCache.Format(StringAlignment.Center, StringAlignment.Center, StringTrimming.EllipsisWord, (StringFormatFlags)0);
            g.DrawString(text, drawCache.Font("Segoe UI", (float)(size * ReleaseUiTextScale), FontStyle.Bold),
                drawCache.Brush(MenuInk), Rectangle.Inflate(rect, -10, -4), format);
        }
    }
#endif

#if !RELEASE_EXPERIENCE_FIXTURES || RELEASE_EXPERIENCE_DIALOG_FIXTURES
    internal sealed class ReleaseQuickStartDialog : Form
    {
        private readonly ReleaseHelpFlow flow = new ReleaseHelpFlow();
        private readonly FlowLayoutPanel body;
        private readonly Label title;
        private readonly Button previous, next, close, allow;
        private readonly System.Windows.Forms.Timer controllerTimer;
        private readonly Func<string, string> prompt;
        private readonly Action<Graphics, Rectangle, string> drawArt;
        private readonly bool consent;
        private readonly Font headingFont;
        private readonly Font rowHeadingFont;

        internal ReleaseQuickStartDialog(double textScale, int page, bool consent,
            Func<string, string> prompt, Action<Graphics, Rectangle, string> drawArt, Func<ReleaseHelpCommand> poll)
        {
            this.prompt = prompt; this.drawArt = drawArt; this.consent = consent;
            flow.OpenAt(page, false);
            Text = consent ? "Diagnostic Sharing" : "How to Play";
            Font = new Font("Segoe UI", (float)(11 * ReleasePreferenceBounds.TextScale(textScale)));
            headingFont = new Font(Font.FontFamily, Font.Size + 6, FontStyle.Bold);
            rowHeadingFont = new Font(Font, FontStyle.Bold);
            BackColor = Color.FromArgb(22, 25, 28); ForeColor = Color.FromArgb(239, 242, 244);
            AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(760, 620); MinimumSize = new Size(520, 420);
            title = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 66, Padding = new Padding(20, 14, 20, 8), Font = headingFont };
            body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(20, 8, 20, 16) };
            FlowLayoutPanel footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12), WrapContents = true };
            previous = ReleaseButton("Previous", delegate { MovePage(-1); });
            next = ReleaseButton("Next", delegate { MovePage(1); });
            close = ReleaseButton(consent ? "Keep Sharing Off" : "Return to Game", delegate { DialogResult = consent ? DialogResult.No : DialogResult.OK; Close(); });
            allow = ReleaseButton("Allow Diagnostic Sharing", delegate { DialogResult = DialogResult.Yes; Close(); });
            if (!consent) { footer.Controls.Add(previous); footer.Controls.Add(next); }
            footer.Controls.Add(close);
            if (consent) footer.Controls.Add(allow);
            Controls.Add(body); Controls.Add(title); Controls.Add(footer);
            CancelButton = close;
            body.SizeChanged += delegate { SizeRows(); };
            controllerTimer = new System.Windows.Forms.Timer { Interval = 60 };
            controllerTimer.Tick += delegate { if (ContainsFocus && poll != null) HandleCommand(poll()); };
            Shown += delegate { SizeRows(); close.Focus(); controllerTimer.Start(); };
            ShowPage();
        }

        private static Button ReleaseButton(string text, EventHandler click)
        {
            Button button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(96, 40), Padding = new Padding(12, 5, 12, 5), Margin = new Padding(4) };
            button.Click += click; return button;
        }

        private void ShowPage()
        {
            title.Text = consent ? "Optional Diagnostic Sharing" : (flow.Page + 1) + " / " + ReleaseHelpContent.PageCount + "  " + ReleaseHelpContent.Titles[flow.Page];
            body.SuspendLayout();
            while (body.Controls.Count > 0) { Control control = body.Controls[0]; body.Controls.RemoveAt(0); control.Dispose(); }
            if (consent)
            {
                AddText("Sharing is OFF by default. Connecting and playing do not require sharing.", true);
                AddText("Allow optional, redacted technical reports to be sent to the connected host to investigate rendering or stability problems. Do not include passwords, saved login tokens, profile files or private chat.", false);
                AddText("This choice belongs to this profile and can be changed in Settings. Manual support reports should be reviewed and redacted before sending.", false);
            }
            else
            {
                Panel sprite = new Panel { Height = 84, Margin = new Padding(0, 0, 0, 8) };
                sprite.Paint += delegate(object sender, PaintEventArgs e) { if (drawArt != null) drawArt(e.Graphics, new Rectangle(0, 2, 54, 78), ""); };
                body.Controls.Add(sprite);
                foreach (ReleaseHelpRow row in ReleaseHelpContent.Pages[flow.Page])
                {
                    if (row.Action.Length != 0)
                    {
                        string action = row.Action;
                        Panel icon = new Panel { Height = 42, Margin = new Padding(0, 2, 0, 2), AccessibleName = prompt(action) };
                        icon.Paint += delegate(object sender, PaintEventArgs e) { if (drawArt != null) drawArt(e.Graphics, new Rectangle(0, 2, 56, 36), action); };
                        body.Controls.Add(icon);
                    }
                    string key = prompt(row.Action);
                    AddText(row.Title + (key.Length == 0 ? "" : "  [" + key + "]"), true);
                    AddText(row.Detail, false);
                }
            }
            previous.Enabled = flow.Page > 0; next.Enabled = flow.Page < ReleaseHelpContent.PageCount - 1;
            body.ResumeLayout(); SizeRows(); body.AutoScrollPosition = Point.Empty;
        }

        private void AddText(string value, bool bold)
        {
            body.Controls.Add(new Label { Text = value, AutoSize = true, Font = bold ? rowHeadingFont : Font, Margin = new Padding(0, bold ? 10 : 2, 0, bold ? 2 : 12), UseMnemonic = false });
        }

        private void SizeRows()
        {
            int width = Math.Max(120, body.ClientSize.Width - body.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4);
            foreach (Control control in body.Controls)
            {
                Label label = control as Label;
                if (label != null) label.MaximumSize = new Size(width, 0);
                else control.Width = width;
            }
        }

        private void MovePage(int direction)
        {
            if (consent) return;
            flow.Handle(direction < 0 ? ReleaseHelpCommand.Previous : ReleaseHelpCommand.Next);
            ShowPage();
        }

        private void HandleCommand(ReleaseHelpCommand command)
        {
            if (command == ReleaseHelpCommand.None) return;
            if (command == ReleaseHelpCommand.Close) close.PerformClick();
            else if (command == ReleaseHelpCommand.Previous) MovePage(-1);
            else if (command == ReleaseHelpCommand.Next) MovePage(1);
            else if (command == ReleaseHelpCommand.FocusPrevious) SelectNextControl(ActiveControl, false, true, true, true);
            else if (command == ReleaseHelpCommand.FocusNext) SelectNextControl(ActiveControl, true, true, true, true);
            else if (command == ReleaseHelpCommand.Accept)
            {
                Button button = ActiveControl as Button;
                if (button != null) button.PerformClick();
            }
            else
            {
                int current = -body.AutoScrollPosition.Y;
                body.AutoScrollPosition = new Point(0, Math.Max(0, current + (command == ReleaseHelpCommand.ScrollUp ? -96 : 96)));
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.PageUp || keyData == Keys.Left) { MovePage(-1); return true; }
            if (keyData == Keys.PageDown || keyData == Keys.Right) { MovePage(1); return true; }
            if (keyData == Keys.Up) { HandleCommand(ReleaseHelpCommand.ScrollUp); return true; }
            if (keyData == Keys.Down) { HandleCommand(ReleaseHelpCommand.ScrollDown); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { controllerTimer.Dispose(); headingFont.Dispose(); rowHeadingFont.Dispose(); Font.Dispose(); }
            base.Dispose(disposing);
        }
    }
#endif
}

