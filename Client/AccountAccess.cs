using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class AccountModalLease : IDisposable
    {
        private readonly bool previous;
        private Action<bool> set;
        private Action resync;
        internal AccountModalLease(Func<bool> read, Action<bool> set, Action resync)
        {
            previous = read(); this.set = set; this.resync = resync; set(true);
        }
        public void Dispose()
        {
            Action<bool> restore = set;
            if (restore == null) return;
            Action sample = resync; set = null; resync = null;
            try { sample(); }
            finally { restore(previous); }
        }
    }

    internal static class AccountKeyboardLayout
    {
        internal const string Letters = "1234567890qwertyuiopasdfghjkl;zxcvbnm,.@!#$%&*()-_";
        internal static readonly string Symbols = BuildSymbols();
        internal static string Characters(bool symbols, bool upper)
        {
            return symbols ? Symbols : upper ? Letters.ToUpperInvariant() : Letters;
        }
        private static string BuildSymbols()
        {
            StringBuilder result = new StringBuilder(32);
            for (char value = '!'; value <= '~'; value++)
                if (!char.IsLetterOrDigit(value)) result.Append(value);
            return result.ToString();
        }
        internal static int NextFocus(int current, int delta, int keySlots, int activeKeys, int total)
        {
            int candidate = (Math.Max(0, current) + total + delta % total) % total;
            int direction = delta < 0 ? -1 : 1;
            for (int i = 0; i < total && candidate >= activeKeys && candidate < keySlots; i++)
                candidate = (candidate + total + direction) % total;
            return candidate;
        }
    }

    internal static class AccountControllerInput
    {
        internal static int ResolveSlot(bool enabled, int preference, int? inputSlotOverride)
        {
            int slot = inputSlotOverride ?? (enabled ? preference : -1);
            return slot >= 0 && slot < 4 ? slot : -1;
        }
        internal static bool AcceptsSlot(int resolved, int candidate)
        {
            return resolved < 0 || resolved == candidate;
        }
    }

    internal static class AccountInputTests
    {
#if ACCOUNT_INPUT_FIXTURES
        private static void Main() { Run(); }
#endif
        internal static void Run()
        {
            string available = AccountKeyboardLayout.Characters(false, false) + AccountKeyboardLayout.Characters(false, true) +
                AccountKeyboardLayout.Characters(true, false) + " ";
            for (char value = ' '; value <= '~'; value++)
                if (available.IndexOf(value) < 0) throw new Exception("Printable ASCII key missing: " + (int)value);
            if (AccountKeyboardLayout.Symbols.Length != 32 || AccountKeyboardLayout.Symbols.Length > AccountKeyboardLayout.Letters.Length)
                throw new Exception("Symbol page escaped fixed keyboard bounds.");
            int slots = AccountKeyboardLayout.Letters.Length, total = slots + 5;
            foreach (int active in new[] { slots, AccountKeyboardLayout.Symbols.Length })
            for (int current = 0; current < total; current++)
            foreach (int delta in new[] { -10, -1, 1, 10 })
            {
                int next = AccountKeyboardLayout.NextFocus(current, delta, slots, active, total);
                if (next < 0 || next >= total || next >= active && next < slots)
                    throw new Exception("Controller focused an inactive keyboard cell.");
            }
            foreach (bool enabled in new[] { false, true })
            for (int preference = -1; preference <= 4; preference++)
            {
                int expected = enabled && preference >= 0 && preference < 4 ? preference : -1;
                if (AccountControllerInput.ResolveSlot(enabled, preference, null) != expected)
                    throw new Exception("Account input ignored the enabled controller preference.");
                for (int assigned = -1; assigned < 4; assigned++)
                {
                    int resolved = AccountControllerInput.ResolveSlot(enabled, preference, assigned);
                    if (resolved != assigned) throw new Exception("P2 runtime input slot used an old profile preference.");
                    for (int pad = 0; pad < 4; pad++)
                        if (AccountControllerInput.AcceptsSlot(resolved, pad) != (assigned < 0 || assigned == pad))
                            throw new Exception("Account/keypad accepted another player's controller.");
                }
            }
            bool blocked = false; int samples = 0; ushort held = 0x1000, previous = 0;
            Func<bool> read = delegate { return blocked; };
            Action<bool> write = delegate(bool value) { blocked = value; };
            Action sample = delegate {
                if (!blocked) throw new Exception("Controller guard released before edge resync.");
                previous = held; samples++;
            };
            AccountModalLease outer = new AccountModalLease(read, write, sample);
            using (new AccountModalLease(read, write, sample))
                if (!blocked) throw new Exception("Nested modal did not block game input.");
            if (!blocked || samples != 1) throw new Exception("Nested close released outer modal.");
            outer.Dispose(); outer.Dispose();
            if (blocked || samples != 2 || (held & ~previous) != 0) throw new Exception("Closing press leaked or lease disposed twice.");
            blocked = true;
            using (new AccountModalLease(read, write, sample)) { }
            if (!blocked) throw new Exception("Existing account guard was not restored.");
            blocked = false;
            try { using (new AccountModalLease(read, write, sample)) { throw new InvalidOperationException("fixture"); } }
            catch (InvalidOperationException) { }
            if (blocked) throw new Exception("Exceptional modal close retained input guard.");
            try { using (new AccountModalLease(read, write, delegate { throw new InvalidOperationException("fixture resync"); })) { } }
            catch (InvalidOperationException) { }
            if (blocked) throw new Exception("Failed resync retained input guard.");
            Console.WriteLine("Account input PASS: printable ASCII/symbol coverage, inactive-cell focus, P2 runtime slot isolation, nested/existing modal guards, exceptions and closing-button edge resync; no profiles, HTTP or GPU.");
        }
    }

#if !ACCOUNT_INPUT_FIXTURES

    internal static class AccountTransportPolicy
    {
        internal static bool ValidNewPasswordLength(string value)
        {
            if (value == null || value.Length > 256 || Encoding.UTF8.GetByteCount(value) > 512) return false;
            int count = 0;
            for (int i = 0; i < value.Length; i++, count++)
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) i++;
            return count >= 15 && count <= 128;
        }
        internal static bool AllowsSecrets(string address, bool allowPrivateLan)
        {
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.UserInfo.Length != 0 ||
                uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
            if (uri.Scheme == "https") return true;
            if (uri.Scheme != "http") return false;
            if (uri.IsLoopback) return true;
            System.Net.IPAddress ip;
            if (!allowPrivateLan || !System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out ip)) return false;
            byte[] bytes = ip.GetAddressBytes();
            if (bytes.Length == 4) return bytes[0] == 10 || bytes[0] == 192 && bytes[1] == 168 ||
                bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31;
            return bytes.Length == 16 && (bytes[0] & 0xfe) == 0xfc;
        }

        internal static string Protect(Profile profile)
        {
            if (!profile.RememberServerSession || string.IsNullOrEmpty(profile.Token)) return "";
            byte[] plain = Encoding.UTF8.GetBytes(profile.Token);
            try { return Convert.ToBase64String(ProtectedData.Protect(plain, Entropy(profile), DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        internal static string Unprotect(Profile profile, string encrypted)
        {
            if (string.IsNullOrEmpty(encrypted)) return "";
            byte[] plain = null;
            try {
                plain = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), Entropy(profile), DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            } catch (CryptographicException) { return ""; }
              catch (FormatException) { return ""; }
            finally { if (plain != null) Array.Clear(plain, 0, plain.Length); }
        }

        private static byte[] Entropy(Profile profile)
        {
            return Encoding.UTF8.GetBytes("DeathHand.ServerSession.v1|" + Profile.NormalizeServerUrl(profile.ServerUrl).ToLowerInvariant() +
                "|" + (profile.Username ?? "").ToLowerInvariant());
        }
    }

    internal sealed partial class Profile
    {
        public bool RememberServerSession = true;
        public string TrustedLanOrigin = "";
    }

    internal sealed partial class NativeServerClient
    {
        internal NativeServerResult AccountRequest(string operation, Dictionary<string, object> values, bool allowPrivateLan = false)
        {
            string[] operations = { "register", "login", "status", "password", "email", "email/verify", "recovery/request", "recovery/reset", "logout" };
            if (Array.IndexOf(operations, operation) < 0) throw new ArgumentException("Invalid account operation.");
            if (operation != "status" && operation != "logout" && !AccountTransportPolicy.AllowsSecrets(profile.ServerUrl, allowPrivateLan))
                return new NativeServerResult { Ok = false, ErrorCode = "SECURE_TRANSPORT_REQUIRED",
                    Error = "Use HTTPS for Internet passwords. Private LAN HTTP requires explicit confirmation; a public HTTP address is not safe." };
            if (allowPrivateLan && AccountTransportPolicy.AllowsSecrets(profile.ServerUrl, true))
                profile.TrustedLanOrigin = Profile.NormalizeServerUrl(profile.ServerUrl);
            Dictionary<string, object> payload = IdentityPayload();
            if (values != null) foreach (KeyValuePair<string, object> pair in values) payload[pair.Key] = pair.Value;
            Dictionary<string, object> response = Post("/api/native/account/" + operation, payload);
            NativeServerResult result = ResultFromResponse(response);
            if (result.Ok && response != null && response.ContainsKey("profile")) ApplyProfileResponse(response);
            return result;
        }
    }

    internal sealed class ServerAccountDialog : Form
    {
        private readonly Profile owner;
        private readonly NativeServerClient client;
        private readonly bool legacy;
        private readonly int inputSlot;
        private readonly ComboBox modes = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox current = Secret();
        private readonly TextBox password = Secret();
        private readonly TextBox confirm = Secret();
        private readonly TextBox email = new TextBox { MaxLength = 254 };
        private readonly TextBox code = new TextBox { MaxLength = 256, UseSystemPasswordChar = true };
        private readonly CheckBox remember = new CheckBox { Text = "Remember sign-in on this Windows account", AutoSize = true };
        private readonly CheckBox lan = new CheckBox { Text = "I trust this private LAN; HTTP does not encrypt passwords", AutoSize = true };
        private readonly Label status = new Label { AutoSize = false };
        private readonly Button submit = new Button { Text = "Continue", Width = 120, Height = 36 };
        private readonly Button cancel = new Button { Text = "Back", Width = 100, Height = 36, DialogResult = DialogResult.Cancel };
        private readonly List<Control> focusOrder = new List<Control>();
        private readonly Label[] labels = new Label[5];
        private readonly System.Windows.Forms.Timer padTimer;
        private readonly ushort[] previous = new ushort[4];
        private bool busy;
        internal NativeServerResult Result;

        private static TextBox Secret() { return new TextBox { UseSystemPasswordChar = true, MaxLength = 256 }; }

        internal ServerAccountDialog(Profile profile, NativeServerClient api, bool enroll, bool accountSettings = false, int? inputSlotOverride = null)
        {
            owner = profile; client = api; legacy = enroll;
            inputSlot = AccountControllerInput.ResolveSlot(profile.ControllerEnabled, profile.ControllerSlot, inputSlotOverride);
            Text = "Death Hand - Server Account";
            ClientSize = new Size(650, 540); StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Font; Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(23, 27, 30); ForeColor = Color.White;
            Label title = new Label { Text = "Server account: " + profile.Username, Font = new Font(Font, FontStyle.Bold),
                Bounds = new Rectangle(20, 16, 610, 28) };
            Label server = new Label { Text = profile.ServerUrl, Bounds = new Rectangle(20, 48, 610, 24), AutoEllipsis = true };
            modes.Items.AddRange(new object[] { "Sign In", "Create Account", "Secure Existing Profile", "Change Password",
                "Recovery Email", "Request Password Reset", "Use Reset Code", "Verify Email", "Sign Out" });
            modes.Bounds = new Rectangle(20, 78, 610, 30);
            TextBox[] fields = { current, password, confirm, email, code };
            string[] names = { "Current password", "Password", "Confirm password", "Optional recovery email", "One-time verification / reset code" };
            for (int i = 0; i < fields.Length; i++) {
                labels[i] = new Label { Text = names[i], Bounds = new Rectangle(20, 120 + i * 44, 245, 26) };
                fields[i].Bounds = new Rectangle(270, 118 + i * 44, 360, 29);
                fields[i].TabIndex = i + 1;
                Controls.Add(labels[i]); Controls.Add(fields[i]);
            }
            remember.Bounds = new Rectangle(20, 346, 610, 24); remember.Checked = owner.RememberServerSession;
            lan.Bounds = new Rectangle(20, 374, 610, 24);
            status.Bounds = new Rectangle(20, 404, 610, 61);
            status.Text = "Passwords need 15-128 characters. Email is optional; recovery needs a host-configured provider and a verified address.";
            Label hints = new Label { Text = "Controller: D-pad focus   A edit/select   Start continue   B back", Bounds = new Rectangle(20, 504, 610, 24) };
            submit.Location = new Point(390, 466); cancel.Location = new Point(530, 466);
            Controls.AddRange(new Control[] { title, server, modes, remember, lan, status, submit, cancel, hints });
            AcceptButton = submit; CancelButton = cancel;
            modes.SelectedIndex = enroll ? 2 : accountSettings ? 3 : 0;
            modes.SelectedIndexChanged += delegate { ConfigureFields(); };
            submit.Click += delegate { Submit(); };
            padTimer = new System.Windows.Forms.Timer { Interval = 70 };
            for (int i = 0; i < 4; i++) { NativeGamepadState state; if (NativeXInput.TryGetState(i, out state)) previous[i] = state.Buttons; }
            padTimer.Tick += delegate { PollController(); };
            Shown += delegate { ConfigureFields(); padTimer.Start(); modes.Focus(); };
            FormClosed += delegate { padTimer.Stop(); padTimer.Dispose(); current.Clear(); password.Clear(); confirm.Clear(); email.Clear(); code.Clear(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            ConfigureFields();
        }

        private void ConfigureFields()
        {
            int mode = modes.SelectedIndex;
            bool[] visible = { mode == 3 || mode == 4, mode == 0 || mode == 1 || mode == 2 || mode == 3 || mode == 6,
                mode == 1 || mode == 2 || mode == 3 || mode == 6, mode == 1 || mode == 2 || mode == 4 || mode == 5, mode == 6 || mode == 7 };
            TextBox[] fields = { current, password, confirm, email, code };
            focusOrder.Clear(); focusOrder.Add(modes);
            for (int i = 0; i < fields.Length; i++) {
                labels[i].Visible = fields[i].Visible = visible[i];
                if (visible[i]) focusOrder.Add(fields[i]);
            }
            labels[1].Text = mode == 2 || mode == 3 || mode == 6 ? "New password" : "Password";
            remember.Visible = mode == 0 || mode == 1 || mode == 2 || mode == 3 || mode == 6;
            if (remember.Visible) focusOrder.Add(remember);
            Uri endpoint;
            lan.Visible = Uri.TryCreate(owner.ServerUrl, UriKind.Absolute, out endpoint) && endpoint.Scheme == "http" && !endpoint.IsLoopback;
            if (lan.Visible) focusOrder.Add(lan);
            focusOrder.Add(submit); focusOrder.Add(cancel);
            submit.Enabled = !busy;
        }

        private void Submit()
        {
            if (busy) return;
            int mode = modes.SelectedIndex;
            string pw = password.Text, old = current.Text, mail = email.Text.Trim(), resetCode = code.Text.Trim();
            if ((mode == 1 || mode == 2 || mode == 3 || mode == 6) && (!AccountTransportPolicy.ValidNewPasswordLength(pw) || pw != confirm.Text)) {
                status.Text = "Use 15-128 characters and enter the same password twice."; return;
            }
            if (mode == 0 && pw.Length == 0) { status.Text = "Enter your password, or choose Create Account."; return; }
            if (mode == 2 && (!legacy || string.IsNullOrWhiteSpace(owner.Token))) {
                status.Text = "Securing an existing profile requires its saved token or operator-authorized recovery."; return;
            }
            Dictionary<string, object> values = new Dictionary<string, object>();
            string operation;
            if (mode == 0 || mode == 1) { operation = mode == 0 ? "login" : "register"; values["password"] = pw; }
            else if (mode == 2 || mode == 3) { operation = "password"; values["currentPassword"] = old; values["newPassword"] = pw; }
            else if (mode == 4) { operation = "email"; values["currentPassword"] = old; }
            else if (mode == 5) operation = "recovery/request";
            else if (mode == 6) { operation = "recovery/reset"; values["resetToken"] = resetCode; values["newPassword"] = pw; }
            else if (mode == 7) { operation = "email/verify"; values["verificationToken"] = resetCode; }
            else operation = "logout";
            if (email.Visible && (mail.Length > 0 || mode == 4)) values["email"] = mail;
            if (mode == 4 && old.Length == 0) { status.Text = "Enter your current password to change your recovery address."; return; }
            bool allowLan = lan.Checked;
            if (!AccountTransportPolicy.AllowsSecrets(owner.ServerUrl, allowLan)) {
                status.Text = "Use HTTPS for Internet sign-in. Only a trusted private LAN may use HTTP with your explicit confirmation."; return;
            }
            busy = true; submit.Enabled = modes.Enabled = cancel.Enabled = false; status.Text = "Contacting the selected server...";
            CrashReporter.SetSecrets(owner.Token, owner.ServerCode, pw, old, resetCode, mail);
            owner.RememberServerSession = remember.Checked;
            ThreadPool.QueueUserWorkItem(delegate {
                NativeServerResult response;
                try { response = client.AccountRequest(operation, values, allowLan); }
                catch { response = new NativeServerResult { Error = "Account request failed. Check the connection and try again." }; }
                values.Clear();
                try { BeginInvoke(new Action(delegate {
                    busy = false; submit.Enabled = modes.Enabled = cancel.Enabled = true;
                    if (!response.Ok) {
                        string error = response.Error ?? "Account request was rejected.";
                        foreach (string secret in new[] { pw, old, resetCode, mail }) if (secret.Length > 0) error = error.Replace(secret, "[redacted]");
                        status.Text = error.Length > 230 ? error.Substring(0, 230) : error; return;
                    }
                    status.Text = string.IsNullOrWhiteSpace(response.QuickplayMessage) ? "Account updated." : response.QuickplayMessage;
                    current.Clear(); password.Clear(); confirm.Clear(); code.Clear();
                    if (operation == "logout") {
                        owner.Token = ""; owner.Save(); Result = response; DialogResult = DialogResult.OK; Close();
                    } else if (operation == "login" || operation == "register" || operation == "password") {
                        Result = response; DialogResult = DialogResult.OK; Close();
                    } else if (operation == "recovery/reset") {
                        owner.Token = ""; modes.SelectedIndex = 0; status.Text = "Password changed. Sign in with your new password.";
                    }
                })); } catch (InvalidOperationException) { }
            });
        }

        private void PollController()
        {
            if (busy || !ContainsFocus) return;
            for (int slot = 0; slot < 4; slot++) {
                if (!AccountControllerInput.AcceptsSlot(inputSlot, slot)) continue;
                NativeGamepadState state;
                if (!NativeXInput.TryGetState(slot, out state)) { previous[slot] = 0; continue; }
                int pressed = state.Buttons & ~previous[slot]; previous[slot] = state.Buttons;
                if ((pressed & NativeXInput.B) != 0) { cancel.PerformClick(); return; }
                if ((pressed & NativeXInput.Start) != 0) { submit.PerformClick(); return; }
                if ((pressed & (NativeXInput.DPadLeft | NativeXInput.DPadRight)) != 0 && modes.Focused) {
                    int direction = (pressed & NativeXInput.DPadRight) != 0 ? 1 : -1;
                    modes.SelectedIndex = (modes.SelectedIndex + modes.Items.Count + direction) % modes.Items.Count; return;
                }
                if ((pressed & (NativeXInput.DPadDown | NativeXInput.DPadUp)) != 0) {
                    int selected = focusOrder.FindIndex(c => c.Focused);
                    int delta = (pressed & NativeXInput.DPadDown) != 0 ? 1 : -1;
                    focusOrder[(Math.Max(0, selected) + focusOrder.Count + delta) % focusOrder.Count].Focus(); return;
                }
                if ((pressed & NativeXInput.A) == 0) continue;
                Control focused = focusOrder.Find(c => c.Focused);
                TextBox text = focused as TextBox;
                if (text != null) using (var keyboard = new AccountControllerKeyboard(text.Text, text.UseSystemPasswordChar, text.MaxLength, inputSlot)) {
                    if (keyboard.ShowDialog(this) == DialogResult.OK) text.Text = keyboard.Value;
                    for (int i = 0; i < 4; i++) { NativeGamepadState latest; if (NativeXInput.TryGetState(i, out latest)) previous[i] = latest.Buttons; }
                }
                else if (focused is CheckBox) ((CheckBox)focused).Checked = !((CheckBox)focused).Checked;
                else if (focused is Button) ((Button)focused).PerformClick();
                else if (focused == modes) modes.SelectedIndex = (modes.SelectedIndex + 1) % modes.Items.Count;
                return;
            }
        }
    }

    internal sealed class AccountControllerKeyboard : Form
    {
        private readonly TextBox input;
        private readonly List<Button> buttons = new List<Button>();
        private readonly System.Windows.Forms.Timer timer;
        private readonly ushort[] previous = new ushort[4];
        private readonly int slot;
        private bool symbolsPage, upper;
        internal string Value { get { return input.Text; } }

        internal AccountControllerKeyboard(string initial, bool secret, int maximum, int controllerSlot)
        {
            slot = controllerSlot; Text = secret ? "Enter password / code" : "Enter text";
            ClientSize = new Size(650, 410); StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; Font = new Font("Segoe UI", 11);
            input = new TextBox { Text = initial, UseSystemPasswordChar = secret, MaxLength = maximum, Bounds = new Rectangle(16, 16, 618, 32) };
            Controls.Add(input);
            string keys = AccountKeyboardLayout.Letters;
            for (int i = 0; i < keys.Length; i++) {
                string key = keys[i].ToString();
                Button button = new Button { Text = key, UseMnemonic = false, Bounds = new Rectangle(16 + i % 10 * 62, 62 + i / 10 * 47, 56, 42) };
                button.Click += delegate { if (input.Text.Length < maximum) input.Text += button.Text; };
                Controls.Add(button); buttons.Add(button);
            }
            Button space = new Button { Text = "Space", Bounds = new Rectangle(16, 306, 118, 40) };
            Button shift = new Button { Text = "Shift", Bounds = new Rectangle(140, 306, 118, 40) };
            Button symbols = new Button { Text = "Symbols", Bounds = new Rectangle(264, 306, 118, 40) };
            Button erase = new Button { Text = "Delete", Bounds = new Rectangle(388, 306, 118, 40) };
            Button done = new Button { Text = "Done", Bounds = new Rectangle(512, 306, 118, 40), DialogResult = DialogResult.OK };
            space.Click += delegate { if (input.Text.Length < maximum) input.Text += " "; };
            shift.Click += delegate { upper = !upper; RefreshKeyboardPage(); };
            symbols.Click += delegate { symbolsPage = !symbolsPage; symbols.Text = symbolsPage ? "Letters" : "Symbols"; RefreshKeyboardPage(); };
            erase.Click += delegate { if (input.Text.Length > 0) input.Text = input.Text.Substring(0, input.Text.Length - 1); };
            Controls.AddRange(new Control[] { space, shift, symbols, erase, done });
            buttons.AddRange(new[] { space, shift, symbols, erase, done });
            Controls.Add(new Label { Text = "D-pad: choose   A: type   Y: symbols   X: delete   Start: done   B: cancel", Bounds = new Rectangle(16, 365, 618, 28) });
            AcceptButton = done;
            timer = new System.Windows.Forms.Timer { Interval = 70 };
            for (int i = 0; i < 4; i++) { NativeGamepadState state; if (NativeXInput.TryGetState(i, out state)) previous[i] = state.Buttons; }
            timer.Tick += delegate {
                if (!ContainsFocus) return;
                for (int i = 0; i < 4; i++) {
                    if (!AccountControllerInput.AcceptsSlot(slot, i)) continue;
                    NativeGamepadState state; if (!NativeXInput.TryGetState(i, out state)) continue;
                    int pressed = state.Buttons & ~previous[i]; previous[i] = state.Buttons;
                    if ((pressed & NativeXInput.B) != 0) { DialogResult = DialogResult.Cancel; Close(); return; }
                    if ((pressed & NativeXInput.Start) != 0) { done.PerformClick(); return; }
                    if ((pressed & NativeXInput.X) != 0) { erase.PerformClick(); return; }
                    if ((pressed & NativeXInput.Y) != 0) { symbols.PerformClick(); return; }
                    int selected = buttons.FindIndex(b => b.Focused);
                    int delta = (pressed & NativeXInput.DPadRight) != 0 ? 1 : (pressed & NativeXInput.DPadLeft) != 0 ? -1 :
                        (pressed & NativeXInput.DPadDown) != 0 ? 10 : (pressed & NativeXInput.DPadUp) != 0 ? -10 : 0;
                    if (delta != 0) { buttons[AccountKeyboardLayout.NextFocus(selected, delta, keys.Length,
                        AccountKeyboardLayout.Characters(symbolsPage, upper).Length, buttons.Count)].Focus(); return; }
                    if ((pressed & NativeXInput.A) != 0) { buttons[Math.Max(0, selected)].PerformClick(); return; }
                }
            };
            Shown += delegate { buttons[0].Focus(); timer.Start(); };
            FormClosed += delegate { timer.Stop(); timer.Dispose(); };
        }

        private void RefreshKeyboardPage()
        {
            int selected = buttons.FindIndex(button => button.Focused);
            string characters = AccountKeyboardLayout.Characters(symbolsPage, upper);
            for (int i = 0; i < AccountKeyboardLayout.Letters.Length; i++)
            {
                buttons[i].Text = i < characters.Length ? characters[i].ToString() : "";
                buttons[i].Enabled = i < characters.Length;
            }
            if (selected >= characters.Length && selected < AccountKeyboardLayout.Letters.Length)
                buttons[characters.Length - 1].Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal sealed partial class GameForm
    {
        private bool accountDialogOpen;
        internal IDisposable HoldAccountModal()
        {
            return new AccountModalLease(delegate { return accountDialogOpen; },
                delegate(bool value) { accountDialogOpen = value; }, ResyncAccountControllerEdges);
        }

        private void ResyncAccountControllerEdges()
        {
            NativeXInput.TryGetState(profile == null ? -1 : profile.ControllerSlot, out controllerState);
            previousControllerState = controllerState;
            NativeXInput.TryGetState(splitSecondPlayer == null ? -1 : splitSecondPlayer.ControllerSlot, out splitSecondControllerState);
            splitSecondPreviousControllerState = splitSecondControllerState;
            clock.Restart();
        }
        private static bool IsProfileLoginError(NativeServerResult result)
        {
            if (result == null) return false;
            string code = result.ErrorCode ?? "";
            return code.StartsWith("ACCOUNT_", StringComparison.Ordinal) || code.StartsWith("SESSION_", StringComparison.Ordinal) ||
                code == "PASSWORD_REQUIRED" || code == "LOGIN_REQUIRED" || code == "AUTH_REQUIRED" ||
                code == "AUTH_FAILED" || code == "SECURE_TRANSPORT_REQUIRED" || IsProfileLoginError(result.Error);
        }
        private NativeServerResult LoginWithAccountPrompt(Profile owner, NativeServerClient client)
        {
            NativeServerResult response = client.Login();
            bool enrollment = response.Auth != null && AccountFlag(response.Auth, "passwordSetupRequired");
            bool challenge = !response.Ok && IsProfileLoginError(response);
            if (!enrollment && !challenge || smpProbeMode || accountDialogOpen) return response;
            if (!EnsureServerPrivacyNotice()) return new NativeServerResult { ErrorCode = "ACCOUNT_CANCELLED", Error = "Server sign-in cancelled." };
            ClearGameplayInputForTextEntry(); EnterMenuMode();
            int inputSlot = ReferenceEquals(owner, splitSecondProfile) && splitScreenActive && splitSecondPlayer != null ?
                splitSecondPlayer.ControllerSlot : owner.ControllerEnabled ? owner.ControllerSlot : -1;
            using (HoldAccountModal()) {
                try {
                    using (var dialog = new ServerAccountDialog(owner, client, enrollment, false, inputSlot))
                        return dialog.ShowDialog(this) == DialogResult.OK && dialog.Result != null ? dialog.Result :
                            new NativeServerResult { ErrorCode = "ACCOUNT_CANCELLED", Error = "Server sign-in cancelled." };
                } finally { CrashReporter.SetSecrets(profile.Token, profile.ServerCode); }
            }
        }

        private static bool AccountFlag(Dictionary<string, object> value, string key)
        {
            object raw; return value != null && value.TryGetValue(key, out raw) && raw is bool && (bool)raw;
        }

        private void OpenServerAccountSettings()
        {
            if (running || online.InLobby) { menuStatus = "Leave the current match/lobby before changing account security."; return; }
            if (!EnsureServerPrivacyNotice()) return;
            ClearGameplayInputForTextEntry(); EnterMenuMode();
            bool signIn = false;
            using (HoldAccountModal()) {
                try {
                    using (var dialog = new ServerAccountDialog(profile, serverClient, false, true)) {
                        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result != null) {
                            profile.Save();
                            if (string.IsNullOrEmpty(profile.Token)) {
                                socketClient.Disconnect(); onlineReady = profileActivationReady = false;
                                menuPage = NativeMenuPage.Profiles; menuIndex = 0; menuStatus = "Signed out of this server.";
                            } else signIn = true;
                        }
                    }
                } finally { CrashReporter.SetSecrets(profile.Token, profile.ServerCode); }
            }
            if (signIn) TryServerLogin();
        }

        private bool EnsureServerPrivacyNotice()
        {
            string origin = Profile.NormalizeServerUrl(profile.ServerUrl) + "|" + profile.ServerCode;
            if (profile.ServerPrivacyOrigin == origin) return true;
            bool accepted = AccountPrivacyPrompt.Confirm(this, profile,
                "This host stores your account, game/economy history, connection IP and text chat. Voice audio is not archived by the game.\n\n" +
                "An optional recovery email stays with this host. Renderer diagnostic sharing is OFF unless you enable it.\n\n" +
                "Only join a host you trust. Continue to " + profile.ServerUrl + "?");
            if (!accepted) return false;
            profile.ServerPrivacyOrigin = origin;
            profile.ReleaseConnectionNoticeSeen = true;
            profile.Save(); return true;
        }

        internal static void RunAccountSecurityClientTests()
        {
            AccountInputTests.Run();
            string emoji = char.ConvertFromUtf32(0x1f600);
            if (AccountTransportPolicy.ValidNewPasswordLength(string.Concat(new string[0])) ||
                AccountTransportPolicy.ValidNewPasswordLength(string.Concat(System.Linq.Enumerable.Repeat(emoji, 8))) ||
                !AccountTransportPolicy.ValidNewPasswordLength(string.Concat(System.Linq.Enumerable.Repeat(emoji, 128))))
                throw new Exception("Unicode password length/byte limits failed.");
            if (!AccountTransportPolicy.AllowsSecrets("https://example.com", false) ||
                !AccountTransportPolicy.AllowsSecrets("http://127.0.0.1:3000", false) ||
                AccountTransportPolicy.AllowsSecrets("http://example.com", true) ||
                AccountTransportPolicy.AllowsSecrets("http://192.168.1.10", false) ||
                !AccountTransportPolicy.AllowsSecrets("http://192.168.1.10", true)) throw new Exception("Account transport boundary failed.");
            Profile owner = new Profile { Username = "SecureFixture", ServerUrl = "http://localhost:3000", Token = "private-session-fixture" };
            string encrypted = AccountTransportPolicy.Protect(owner);
            if (string.IsNullOrEmpty(encrypted) || encrypted.Contains(owner.Token) || AccountTransportPolicy.Unprotect(owner, encrypted) != owner.Token)
                throw new Exception("Remembered session encryption failed.");
            Profile other = new Profile { Username = "DifferentFixture", ServerUrl = owner.ServerUrl };
            if (AccountTransportPolicy.Unprotect(other, encrypted) != "") throw new Exception("Session moved across account identity.");
            owner.RememberServerSession = false;
            if (AccountTransportPolicy.Protect(owner) != "") throw new Exception("Unremembered session was persisted.");
            string previous = Profile.TestDataDirectory;
            string fixture = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "death-hand-account-profile-" + Guid.NewGuid().ToString("N"));
            Profile.TestDataDirectory = fixture;
            try {
                Profile saved = Profile.CreateNew("LegacyAccountName24Chars", "http://localhost:3000");
                saved.Token = "private-remembered-session-fixture"; saved.TrustedLanOrigin = "http://192.168.1.10:3000";
                saved.Save();
                Profile loaded = Profile.LoadById(saved.ProfileId);
                if (loaded.Username != "LegacyAccountName24Chars" || loaded.Token != saved.Token ||
                    loaded.TrustedLanOrigin != saved.TrustedLanOrigin) throw new Exception("Stored account identity/session changed.");
                foreach (string file in System.IO.Directory.GetFiles(fixture, "*.txt", System.IO.SearchOption.AllDirectories))
                    if (System.IO.File.ReadAllText(file).Contains(saved.Token)) throw new Exception("Plain session token persisted.");
            } finally {
                Profile.TestDataDirectory = previous;
                if (System.IO.Directory.Exists(fixture)) System.IO.Directory.Delete(fixture, true);
            }
            Console.WriteLine("Account password transport, DPAPI remembered-session isolation and explicit privacy boundary PASS");
        }
    }

    internal sealed partial class Profile
    {
        public string ServerPrivacyOrigin = "";
    }

    internal static class AccountPrivacyPrompt
    {
        internal static IDisposable HoldModal(Form parent)
        {
            for (Form current = parent; current != null; current = current.Owner)
            {
                GameForm game = current as GameForm;
                if (game != null) return game.HoldAccountModal();
            }
            return null;
        }

        internal static bool Confirm(Form parent, Profile owner, string text)
        {
            using (HoldModal(parent))
            using (Form dialog = new Form { Text = "Server Privacy", ClientSize = new Size(650, 320),
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false, Font = new Font("Segoe UI", 11),
                BackColor = Color.FromArgb(23, 27, 30), ForeColor = Color.White })
            using (var timer = new System.Windows.Forms.Timer { Interval = 70 })
            {
                Button yes = new Button { Text = "Continue", DialogResult = DialogResult.Yes, Bounds = new Rectangle(366, 235, 126, 36) };
                Button no = new Button { Text = "Back", DialogResult = DialogResult.No, Bounds = new Rectangle(506, 235, 124, 36) };
                dialog.Controls.AddRange(new Control[] { new Label { Text = text, Bounds = new Rectangle(20, 18, 610, 205) }, yes, no,
                    new Label { Text = "A / Enter: select    B / Escape: back", Bounds = new Rectangle(20, 283, 610, 24) } });
                dialog.AcceptButton = yes; dialog.CancelButton = no;
                ushort[] previous = new ushort[4];
                for (int i = 0; i < 4; i++) { NativeGamepadState pad; if (NativeXInput.TryGetState(i, out pad)) previous[i] = pad.Buttons; }
                timer.Tick += delegate {
                    if (!dialog.ContainsFocus) return;
                    for (int i = 0; i < 4; i++) {
                        if (owner.ControllerEnabled && owner.ControllerSlot >= 0 && owner.ControllerSlot != i) continue;
                        NativeGamepadState pad; if (!NativeXInput.TryGetState(i, out pad)) continue;
                        int pressed = pad.Buttons & ~previous[i]; previous[i] = pad.Buttons;
                        if ((pressed & NativeXInput.B) != 0) { no.PerformClick(); return; }
                        if ((pressed & (NativeXInput.DPadLeft | NativeXInput.DPadRight | NativeXInput.DPadUp | NativeXInput.DPadDown)) != 0) {
                            if (no.Focused) yes.Focus(); else no.Focus(); return;
                        }
                        if ((pressed & NativeXInput.A) != 0) { if (no.Focused) no.PerformClick(); else yes.PerformClick(); return; }
                    }
                };
                timer.Start(); return dialog.ShowDialog(parent) == DialogResult.Yes;
            }
        }
    }
#endif
}
