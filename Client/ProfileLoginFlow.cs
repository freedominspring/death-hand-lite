using System;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private bool profileActivationReady;

        private void CompleteProfileActivationMenu()
        {
            menuPage = profileActivationReady ? NativeMenuPage.Main : NativeMenuPage.Profiles;
            menuIndex = 0;
            if (!LiteOffline.Enabled && profileActivationReady && !smpProbeMode) ShowReleaseFirstRun();
        }

        private static void RunProfileLoginFlowSelfTest()
        {
            foreach (string code in new[] { "ACCOUNT_AUTH_REQUIRED", "SESSION_INVALID", "AUTH_FAILED", "PASSWORD_REQUIRED", "SECURE_TRANSPORT_REQUIRED" })
                RequireShooter(IsProfileLoginError(new NativeServerResult { ErrorCode = code, Error = "Account request failed." }),
                    "Generic account response misreported as server unavailable.");
            foreach (string error in new[] { "Saved profile token required.", "Saved login token required. Select your saved profile.",
                "The online username has already been claimed on this server." })
                RequireShooter(IsProfileLoginError(error), "Profile authentication error misreported as server unavailable.");
            foreach (string error in new[] { "Connection refused", "Wrong server edition", "Short code required", "Client/server version mismatch" })
                RequireShooter(!IsProfileLoginError(error), "Connection error misreported as a profile login error.");
            RunAuthorityFixture(delegate(GameForm form) {
                form.profileActivationReady = false;
                form.menuStatus = "Profile login failed: Saved profile token required.";
                form.CompleteProfileActivationMenu();
                RequireShooter(form.menuPage == NativeMenuPage.Profiles && form.menuStatus.StartsWith("Profile login failed"),
                    "Failed activation left profile selection or overwrote its error.");
                form.profileActivationReady = true;
                form.CompleteProfileActivationMenu();
                RequireShooter(form.menuPage == NativeMenuPage.Main, "Successful activation cannot reach mode selection.");
            });
            Console.WriteLine(ClientEdition + " profile login classification and success-only menu transition PASS");
        }
    }
}
