using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private long nextCrashContext;
        private string lastCrashState = "";

        internal static void TestCrashContextFixture()
        {
            RunAuthorityFixture(delegate(GameForm form)
            {
                foreach (string map in new[] { "bunker", "colditz" })
                {
                    form.selectedMapIndex = map == "bunker" ? 0 : 1;
                    form.LoadContentForCurrentMap();
                    form.profile.Token = "private-profile-token-test";
                    form.profile.ServerCode = "ABCD-EFGH";
                    form.splitScreenActive = true;
                    form.splitSecondPlayer = new SplitScreenPlayerState { Username = "ContextTwo", Hp = 47, Score = 123 };
                    form.UpdateCrashContext(true);
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < 10000; i++) form.UpdateCrashContext();
                    watch.Stop();
                    if (watch.ElapsedMilliseconds > 250) throw new InvalidOperationException("Crash-context throttle budget exceeded");
                    string path = CrashReporter.WriteReport("game_context_fixture", new InvalidOperationException("fixture diagnostic"), false);
                    string report = System.IO.File.ReadAllText(path);
                    if (!report.Contains("Map: " + map) || !report.Contains("P2: ContextTwo") || !report.Contains("Active renderer:") ||
                        !report.Contains("Graphics settings:") || report.Contains("Context capture unavailable"))
                        throw new InvalidOperationException("Real game crash context missing: " + map);
                }
            });
        }

        private void UpdateCrashContext(bool force = false)
        {
            if (!CrashReporter.Enabled) return;
            long now = Stopwatch.GetTimestamp();
            if (!force && now < nextCrashContext) return;
            nextCrashContext = now + Stopwatch.Frequency;
            try
            {
                CrashReporter.SetSecrets(profile == null ? "" : profile.Token, profile == null ? "" : profile.ServerCode,
                    splitSecondProfile == null ? "" : splitSecondProfile.Token, splitSecondProfile == null ? "" : splitSecondProfile.ServerCode);
                var b = new StringBuilder(3500);
                b.AppendLine("Context captured UTC: " + DateTime.UtcNow.ToString("O"));
                b.AppendLine("Map: " + (content == null ? "(not loaded)" : content.MapId));
                b.AppendLine("Mode: " + activeGameMode + "; deathmatch variant: " + deathmatchMode);
                b.AppendLine("Running/paused/gameOver: " + running + "/" + paused + "/" + gameOver);
                b.AppendLine("Menu: " + menuPage + "; selection: " + menuIndex + "; text-entry mode: " + textEntryMode + " (contents excluded)");
                b.AppendLine("Run ID: " + currentRunId + "; pending finish: " + (pendingRunFinish != null) + "; in flight: " + pendingRunFinishInFlight);
                b.AppendLine("Server ready: " + onlineReady + "; version blocked: " + serverVersionBlocked);
                b.AppendLine("Socket live: " + (socketClient != null && socketClient.IsLive) + "; lobby: " + (online != null && online.InLobby));
                if (profile != null)
                {
                    b.AppendLine("Profile: " + profile.Username + "; local profile ID: " + profile.ProfileId + "; cached XP: " + profile.TotalXp + "; level: " + profile.Level);
                    b.AppendLine("Server endpoint (no credentials/path/query): " + CrashReporter.SafeEndpoint(profile.ServerUrl));
                    b.AppendLine("Graphics settings: renderer=" + profile.RendererMode + "; textures=" + profile.TextureResolution + "; scale=" + profile.RenderScale +
                        "; filtering=" + profile.TextureFiltering + "; splitQuality=" + profile.SplitScreenQuality + "; assist=" + profile.SplitScreenPerformanceAssist +
                        "; vsync=" + profile.VSync + "; fpsCap=" + profile.FpsCap + "; corpses=" + profile.PersistentCorpses);
                    b.AppendLine("Display settings: mode=" + profile.DisplayMode + "; resolution=" + profile.DisplayResolution +
                        "; monitor=" + profile.DisplayDevice + "; client size=" + ClientSize);
                    b.AppendLine("Input settings: sensitivity=" + profile.Sensitivity.ToString(CultureInfo.InvariantCulture) + "; acceleration=" + profile.MouseAcceleration.ToString(CultureInfo.InvariantCulture) +
                        "; ADS=" + profile.AimMode + "; controller=" + profile.ControllerEnabled + "; controller slot=" + profile.ControllerSlot);
                }
                b.AppendLine("P1 position/aim: " + playerX.ToString("F3", CultureInfo.InvariantCulture) + "," + playerY.ToString("F3", CultureInfo.InvariantCulture) +
                    "; yaw=" + playerAngle.ToString("F3", CultureInfo.InvariantCulture) + "; pitch=" + pitch.ToString("F3", CultureInfo.InvariantCulture) +
                    "; health=" + playerHp.ToString("F2", CultureInfo.InvariantCulture) + "; armor=" + armor + "; stance=" + stance + "; ADS=" + adsHeld);
                b.AppendLine("Wave/score/points/kills: " + wave + "/" + score + "/" + points + "/" + kills);
                b.AppendLine("Split screen: " + splitScreenActive);
                if (explorationSmpActive || explorationSmpJoinPending)
                    b.AppendLine("SMP active/joining/awaiting render/present: " + explorationSmpActive + "/" + explorationSmpJoinPending + "/" +
                        explorationSmpAwaitingRender + "/" + explorationSmpAwaitingPresent + "; XYZ=" +
                        explorationSmpX.ToString("F3", CultureInfo.InvariantCulture) + "," + explorationSmpY.ToString("F3", CultureInfo.InvariantCulture) + "," +
                        explorationSmpZ.ToString("F3", CultureInfo.InvariantCulture) + "; yaw/pitch=" + explorationSmpYaw + "/" + explorationSmpPitch +
                        "; chunk=" + explorationSmpChunkX + "," + explorationSmpChunkY + "," + explorationSmpChunkZ +
                        "; health/magic=" + explorationSmpHealth + "/" + explorationSmpMagic + "; night=" + explorationSmpNight);
                if (splitSecondPlayer != null && splitScreenActive)
                    b.AppendLine("P2: " + splitSecondPlayer.Username + "; health=" + splitSecondPlayer.Hp + "; score=" + splitSecondPlayer.Score + "; weapon index=" + splitSecondPlayer.WeaponIndex);
                if (weapons != null) for (int i = 0; i < weapons.Length; i++)
                    if (weapons[i] != null) b.AppendLine("Weapon " + i + (i == weaponIndex ? " [selected]" : "") + ": " + weapons[i].Id + "; ammo=" + weapons[i].Ammo + "; reserve=" + weapons[i].Reserve);
                b.AppendLine("Reload/melee/throw timers: " + reloadTimer + "/" + meleeTimer + "/" + throwTimer);
                b.AppendLine("Entities: enemies=" + (zombies == null ? 0 : zombies.Count) + "; DM bots=" + (deathmatchBots == null ? 0 : deathmatchBots.Count) +
                    "; co-op bots=" + (hordeBots == null ? 0 : hordeBots.Count) + "; pickups=" + (pickups == null ? 0 : pickups.Count) + "; corpses=" + (corpses == null ? 0 : corpses.Count) +
                    "; props=" + (worldProps == null ? 0 : worldProps.Count) + "; doors=" + (worldDoors == null ? 0 : worldDoors.Count));
                b.AppendLine("Window: " + ClientSize + "; game rectangle: " + gameRect + "; render size: " + RenderWidth + "x" + RenderHeight);
                b.AppendLine("Generated/presented serial: " + generatedFrameSerial + "/" + presentedFrameSerial + "; fallbacks: " + rendererFallbackCount);
                b.AppendLine("Active renderer: " + (renderer == null ? "(not initialized)" : renderer.Id));
                var gpu = renderer as ExperimentalGpuDeadSignalRenderer;
                if (gpu != null && gpu.LastLiveStatus != null)
                {
                    var s = gpu.LastLiveStatus;
                    b.AppendLine("OpenGL vendor/GPU/version: " + s.GlVendor + " / " + s.GlRenderer + " / " + s.GlVersion);
                    b.AppendLine("OpenGL presented/failed: " + s.Presented + "/" + s.Failed + "; swaps: " + s.SwapCount + "; error: " + s.Error);
                }
                if (performance != null)
                    b.AppendLine("Profiler enabled: " + performance.Enabled + "; last tick work ms: " + performance.TickWorkMs +
                        "; last present interval ms: " + performance.PresentIntervalMs + "; present age ms: " + performance.PresentAgeMs +
                        "; successful/failed presents: " + performance.SuccessfulPresents + "/" + performance.FailedPresents +
                        " (unavailable/zero values are not an FPS claim when profiling is off)");
                CrashReporter.SetContext(b.ToString());
                string state = (profile == null ? "" : profile.ProfileId) + " | " + (content == null ? "startup" : content.MapId) + " | " + activeGameMode +
                    " | " + menuPage + " | " + running + "/" + paused + "/" + gameOver + " | weapon=" + weaponIndex;
                if (state != lastCrashState) { CrashReporter.Note(state); lastCrashState = state; }
            }
            catch (Exception error) { CrashReporter.Note("Context capture unavailable: " + error.GetType().Name); }
        }
    }
}
