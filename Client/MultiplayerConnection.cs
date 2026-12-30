using System;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private const string ClientEdition = "local";
        private double versionCheckTimer = 5.0;
        private bool versionCheckInFlight;
        private bool serverVersionBlocked;
        private string versionNoticeKey = "";

        private void SelectImportedServerSession(Profile imported)
        {
            if (socketClient != null) socketClient.Disconnect();
            localServerSession = new LocalServerSelection { Url = imported.ServerUrl, Code = imported.ServerCode };
            onlineReady = false;
            profileDirectoryReady = false;
            serverVersionBlocked = false;
            versionNoticeKey = "";
            versionCheckTimer = 0.0;
            InvalidateProfileSummaryCache();
        }

        private void SelectLanServer()
        {
            if (running || online.InLobby) { menuStatus = "Leave the match/lobby before changing servers."; return; }
            EnterMenuMode();
            string selected = LanServerBrowser.Pick(ClientEdition, profile.ServerUrl);
            if (string.IsNullOrWhiteSpace(selected)) return;
            socketClient.Disconnect();
            profile.ChangeServerEndpoint(selected, "");
            localServerSession = new LocalServerSelection { Url = profile.ServerUrl };
            profile.Save();
            onlineReady = false;
            serverVersionBlocked = false;
            versionNoticeKey = "";
            versionCheckTimer = 0.0;
            InvalidateProfileSummaryCache();
            NativeServerResult health = serverClient.ServerHealth();
            profileDirectoryReady = health.Ok;
            menuPage = NativeMenuPage.Profiles;
            menuIndex = 0;
            menuStatus = health.Ok ? "Server selected. Enter the host\'s short code, then choose a profile." : health.Error;
            if (health.Ok) BeginTextEntry(TextEntryMode.ServerCode, "");
        }

        private void UpdateConnectedServerVersion(double dt)
        {
            if (!onlineReady && !profileDirectoryReady) return;
            versionCheckTimer -= dt;
            if (versionCheckTimer > 0.0 || versionCheckInFlight) return;
            versionCheckTimer = 30.0;
            versionCheckInFlight = true;
            string address = profile.ServerUrl;
            ThreadPool.QueueUserWorkItem(delegate
            {
                NativeServerResult result = serverClient.ServerHealth();
                RunOnUi(delegate
                {
                    versionCheckInFlight = false;
                    if (profile.ServerUrl != address || !result.Ok) return;
                    string required = FirstNonEmpty(result.RequiredVersion, result.Version);
                    string notice = address + "|" + required;
                    if (!IsVersionNewer(required, NativeServerClient.ProtocolVersion) || versionNoticeKey == notice) return;
                    versionNoticeKey = notice;
                    serverVersionBlocked = true;
                    paused = true;
                    ClearGameplayInputForTextEntry();
                    EnterMenuMode();
                    menuStatus = "Server updated to " + required + ". Restart/update before reconnecting.";
                    HandleServerVersionUpdate(result, false);
                });
            });
        }
    }
}
