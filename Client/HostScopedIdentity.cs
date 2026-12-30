using System;

namespace DeadSignalNative
{
    internal sealed partial class Profile
    {
        public string TokenServerOrigin = "";

        private string CredentialOrigin {
            get { return NormalizeServerUrl(ServerUrl).ToLowerInvariant() + "|" + NormalizeServerCode(ServerCode); }
        }

        internal void BindSessionToCurrentHostIfUnscoped()
        {
            if (!string.IsNullOrEmpty(Token) && string.IsNullOrEmpty(TokenServerOrigin)) TokenServerOrigin = CredentialOrigin;
        }

        internal void DropForeignHostCredentials()
        {
            if (!string.IsNullOrEmpty(TokenServerOrigin) && TokenServerOrigin != CredentialOrigin) {
                Token = ""; UserId = ""; TokenServerOrigin = "";
                ServerPrivacyOrigin = ""; TrustedLanOrigin = "";
            }
        }

        internal void AcceptServerSession(string token)
        {
            Token = token ?? "";
            TokenServerOrigin = string.IsNullOrEmpty(Token) ? "" : CredentialOrigin;
        }

        internal void ChangeServerEndpoint(string url, string code)
        {
            string targetUrl = NormalizeServerUrl(url), targetCode = NormalizeServerCode(code);
            if (!string.Equals(NormalizeServerUrl(ServerUrl), targetUrl, StringComparison.OrdinalIgnoreCase) ||
                NormalizeServerCode(ServerCode) != targetCode) {
                Token = ""; UserId = ""; TokenServerOrigin = "";
                ServerPrivacyOrigin = ""; TrustedLanOrigin = "";
            }
            ServerUrl = targetUrl; ServerCode = targetCode;
        }
    }

    internal sealed partial class GameForm
    {
        internal static void RunHostCredentialTests()
        {
            Profile profile = new Profile { Username = "HostFixture", ServerUrl = "https://host-a.example",
                ServerCode = "CODE-A", UserId = "user-a", Token = "private-host-a-session" };
            profile.BindSessionToCurrentHostIfUnscoped();
            profile.ChangeServerEndpoint("https://host-a.example/", "code-a");
            if (profile.Token.Length == 0) throw new Exception("Equivalent endpoint lost its session.");
            profile.ChangeServerEndpoint("https://host-b.example", "CODE-A");
            if (profile.Token.Length != 0 || profile.UserId.Length != 0) throw new Exception("Foreign host received prior credentials.");
            profile.AcceptServerSession("private-host-b-session"); profile.UserId = "user-b";
            profile.ChangeServerEndpoint(profile.ServerUrl, "CODE-B");
            if (profile.Token.Length != 0) throw new Exception("Different Local server identity retained a session.");
            profile.AcceptServerSession("private-host-b-session");
            profile.ServerUrl = "https://host-c.example";
            profile.DropForeignHostCredentials();
            if (profile.Token.Length != 0) throw new Exception("Unmediated endpoint change leaked credentials.");
            Console.WriteLine("Host-scoped sessions PASS: equivalent endpoints, foreign host/code changes and direct-edit backstop.");
            if (!CurrencyInput.ValidGold("1.12345678", 8) || CurrencyInput.ValidGold("1.123456789", 8) ||
                !CurrencyInput.ValidGold("1.123456789012", 12) || CurrencyInput.ValidGold("NaN", 12))
                throw new Exception("Exact currency input limits failed.");
        }
    }

    internal sealed partial class NativeServerClient
    {
        private static NativeServerResult InvalidGoldInput()
        {
            return new NativeServerResult { ErrorCode = "GOLD_AMOUNT_INVALID",
                Error = "Enter an exact nonnegative GOLD amount with at most 8 decimal places." };
        }
    }
}
