using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    // Persist each request ID before mutation. Reconcile replays that intent before reading state;
    // uncertain/conflicting replies retain the ID until a matching commit or terminal denial.
#if !ECONOMY_INTENT_FIXTURES
    internal sealed partial class Profile
    {
        internal static string TransactionIntentDirectory
        {
            get { return Path.Combine(DataDir, "transaction_intents"); }
        }
    }

    internal sealed partial class NativeServerClient
    {
        private EconomyIntentFileStore economyIntentFileStore;
        private string economyIntentDirectory;

        public Dictionary<string, object> PostEconomyIntent(string route, Dictionary<string, object> payload)
        {
            return ExecuteDurableEconomyIntent(route, payload, false);
        }

        public Dictionary<string, object> ReconcileEconomyIntent()
        {
            return ExecuteDurableEconomyIntent(null, null, true);
        }

        private Dictionary<string, object> ExecuteDurableEconomyIntent(string route, Dictionary<string, object> payload, bool reconcile)
        {
            lock (requestLock)
            {
                try
                {
                    Dictionary<string, object> identity = IdentityPayload();
                    string userId = EconomyIntentPolicy.StringField(identity, "userId");
                    string token = EconomyIntentPolicy.StringField(identity, "token");
                    string serverCode = EconomyIntentPolicy.StringField(identity, "serverCode");
                    if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
                        return EconomyIntentPolicy.Failure("ECONOMY_AUTH_REQUIRED", "Sign in before making or reconciling an economy transaction.", false, null);
                    string serverUrl = profile.ServerUrl;
                    string scope = EconomyIntentIdentity.Scope(userId, serverUrl, serverCode);
                    string directory = Profile.TransactionIntentDirectory;
                    if (economyIntentFileStore == null || !string.Equals(economyIntentDirectory, directory, StringComparison.Ordinal))
                    {
                        economyIntentFileStore = new EconomyIntentFileStore(directory);
                        economyIntentDirectory = directory;
                    }
                    // Freeze endpoint/credentials together; a UI profile switch cannot redirect a replay.
                    Profile snapshot = new Profile {
                        ProfileId = profile.ProfileId, UserId = userId, Token = token,
                        Username = EconomyIntentPolicy.StringField(identity, "username"),
                        ServerUrl = serverUrl, ServerCode = serverCode, TrustedLanOrigin = profile.TrustedLanOrigin
                    };
                    NativeServerClient sender = new NativeServerClient(snapshot);
                    Func<string, Dictionary<string, object>, Dictionary<string, object>> send = delegate(string path, Dictionary<string, object> args)
                    {
                        Dictionary<string, object> body = new Dictionary<string, object>(identity);
                        foreach (KeyValuePair<string, object> pair in args) body[pair.Key] = pair.Value;
                        long order = ++nextProfileResponseOrder;
                        Dictionary<string, object> response = sender.Post(path, body);
                        if (response != null) response["_clientProfileResponseOrder"] = order;
                        return response;
                    };
                    EconomyIntentCoordinator coordinator = new EconomyIntentCoordinator(economyIntentFileStore);
                    Dictionary<string, object> result = reconcile ? coordinator.Reconcile(scope, send) : coordinator.Post(scope, route, payload, send);
                    if (!EconomyIntentIdentity.Matches(scope, profile.UserId, profile.ServerUrl, profile.ServerCode))
                        return EconomyIntentPolicy.Failure("ECONOMY_CONTEXT_CHANGED", "The account or host changed. Refresh the current account; the original journal remains bound to its account and host.", true, null);
                    if (reconcile && !EconomyIntentPolicy.BoolField(result, "economyIntentPending"))
                    {
                        // Read-only state refresh never allocates a new economic request ID.
                        Dictionary<string, object> state = send("/api/native/economy/state", new Dictionary<string, object>());
                        if (!EconomyIntentIdentity.Matches(scope, profile.UserId, profile.ServerUrl, profile.ServerCode))
                            return EconomyIntentPolicy.Failure("ECONOMY_CONTEXT_CHANGED", "The account or host changed during refresh.", false, null);
                        return state;
                    }
                    return result;
                }
                catch (EconomyIntentException error) { return EconomyIntentPolicy.Failure(error.Code, error.Message, true, null); }
                catch (IOException) { return EconomyIntentPolicy.StorageFailure(null); }
                catch (UnauthorizedAccessException) { return EconomyIntentPolicy.StorageFailure(null); }
                catch (CryptographicException) { return EconomyIntentPolicy.StorageFailure(null); }
                catch (System.Security.SecurityException) { return EconomyIntentPolicy.StorageFailure(null); }
            }
        }
    }
#endif

    internal static class EconomyIntentIdentity
    {
        internal static string Scope(string userId, string address, string serverCode)
        {
            if (string.IsNullOrWhiteSpace(userId) || userId.Length > 256)
                throw new EconomyIntentException("ECONOMY_AUTH_REQUIRED", "An immutable authenticated account ID is required.");
            Uri endpoint;
            if (!Uri.TryCreate(address, UriKind.Absolute, out endpoint) ||
                (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps) ||
                endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
                throw new EconomyIntentException("ECONOMY_HOST_INVALID", "Use an HTTP(S) host address without credentials, query or fragment.");
            string host = endpoint.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped).ToLowerInvariant();
            string path = endpoint.GetComponents(UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/');
            string canonical = host + "/" + path;
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            return Hash(serializer.Serialize(new[] { userId, canonical, serverCode ?? "" }));
        }

        internal static bool Matches(string scope, string userId, string address, string code)
        {
            try { return scope == Scope(userId, address, code); }
            catch (EconomyIntentException) { return false; }
        }

        internal static string Hash(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder result = new StringBuilder(64);
                foreach (byte value in hash) result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }

        internal static void ValidateScope(string scope)
        {
            if (scope == null || !Regex.IsMatch(scope, "^[a-f0-9]{64}$", RegexOptions.CultureInvariant))
                throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Invalid transaction namespace.");
        }
    }

    internal sealed class EconomyIntentException : Exception
    {
        internal readonly string Code;
        internal EconomyIntentException(string code, string message) : base(message) { Code = code; }
    }

    internal static class EconomyIntentPolicy
    {
        private const string Prefix = "/api/native/economy/";
        private const string SmpPrefix = "/api/native/exploration-smp/";
        internal const string RetryAdvice = " Retry the same action or reconcile the saved request; do not start a replacement transaction.";
        private static readonly Dictionary<string, string[]> Fields = new Dictionary<string, string[]>(StringComparer.Ordinal) {
            { Prefix + "sync-mining", new string[0] },
            { Prefix + "buy-miner", new[] { "minerId" } },
            { Prefix + "buy-card", new[] { "cardId" } },
            { Prefix + "equip-card", new[] { "cardInstanceId" } },
            { Prefix + "send-gold", new[] { "toUsername", "amountGold" } },
            { Prefix + "send-card", new[] { "toUsername", "cardInstanceId" } },
            { Prefix + "send-miner", new[] { "toUsername", "minerInstanceId" } },
            { Prefix + "list-card", new[] { "cardInstanceId", "priceGold" } },
            { Prefix + "cancel-card-listing", new[] { "listingId" } },
            { Prefix + "buy-card-listing", new[] { "listingId" } },
            { Prefix + "list-miner", new[] { "minerInstanceId", "priceGold" } },
            { Prefix + "cancel-miner-listing", new[] { "listingId" } },
            { Prefix + "buy-miner-listing", new[] { "listingId" } },
            { SmpPrefix + "town-service", new[] { "entityId", "serviceId" } },
            { SmpPrefix + "fast-travel", new[] { "x", "y", "z", "method" } }
        };
        private static readonly HashSet<string> TransportOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "username", "userId", "actorId", "profileId", "token", "password", "currentPassword",
            "newPassword", "email", "authorization", "secret", "session", "identity",
            "recoverExistingProfile", "clientVersion", "protocolVersion", "serverCode",
            "character", "selectedMapId", "settingsSnapshot", "requestId"
        };

        internal static Dictionary<string, object> Arguments(string route, Dictionary<string, object> payload)
        {
            string[] fields;
            if (route == null || !Fields.TryGetValue(route, out fields))
                throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "This endpoint is not an allowlisted economy mutation.");
            Dictionary<string, object> args = new Dictionary<string, object>(StringComparer.Ordinal);
            if (payload != null)
                foreach (string key in payload.Keys)
                    if (Array.IndexOf(fields, key) < 0 && !TransportOnly.Contains(key))
                        throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "An unsupported economy argument was supplied.");
            foreach (string field in fields)
            {
                object raw;
                if (payload == null || !payload.TryGetValue(field, out raw) || raw == null)
                    throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "A required economy argument is missing.");
                string value = raw as string;
                if (value == null && (raw is int || raw is long || raw is decimal))
                    value = Convert.ToString(raw, CultureInfo.InvariantCulture);
                if (value == null)
                    throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Economy arguments must be bounded scalar values.");
                value = value.Trim();
                if (field == "amountGold" || field == "priceGold")
                {
                    if (!Regex.IsMatch(value, "^[0-9]{1,16}(\\.[0-9]{1,12})?$", RegexOptions.CultureInvariant))
                        throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Enter an exact decimal GOLD amount.");
                }
                else if (route == SmpPrefix + "fast-travel" && (field == "x" || field == "y" || field == "z"))
                {
                    int coordinate;
                    if (value.Length > 11 || !int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out coordinate))
                        throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Paid travel requires exact signed 32-bit coordinates.");
                    value = coordinate.ToString(CultureInfo.InvariantCulture);
                }
                else if (route == SmpPrefix + "fast-travel" && field == "method")
                {
                    string method = value.ToLowerInvariant();
                    if (method != "score" && method != "score_points" && method != "money")
                        throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Only Score Points travel is an economy intent.");
                    value = "score_points";
                }
                else if (field == "toUsername")
                {
                    // The transfer recipient is a business argument, never the sender's identity.
                    if (value.Length < 1 || value.Length > 64 || value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0 || value.IndexOf('\0') >= 0)
                        throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Invalid transfer recipient.");
                }
                else if (!Regex.IsMatch(value, "^[A-Za-z0-9:_.-]{1,128}$", RegexOptions.CultureInvariant))
                    throw new EconomyIntentException("ECONOMY_INTENT_INVALID", "Invalid economy asset identifier.");
                args[field] = value;
            }
            return args;
        }

        internal static bool SameArguments(Dictionary<string, object> left, Dictionary<string, object> right)
        {
            if (left.Count != right.Count) return false;
            foreach (KeyValuePair<string, object> pair in left)
            {
                object other;
                if (!right.TryGetValue(pair.Key, out other) || !Equals(pair.Value, other)) return false;
            }
            return true;
        }

        internal static bool Definitive(Dictionary<string, object> response, string requestId)
        {
            if (response == null) return false;
            object ok;
            if (!response.TryGetValue("ok", out ok) || !(ok is bool)) return false;
            string code = StringField(response, "code");
            if (code.Length == 0) code = StringField(response, "errorCode");
            switch (code)
            {
                case "AUTH_FAILED": case "ACCOUNT_AUTH_REQUIRED": case "ECONOMY_AUTH_REQUIRED":
                case "ECONOMY_INTENT_CONFLICT": case "ECONOMY_RECEIPT_PENDING": case "ECONOMY_DISABLED":
                case "ECONOMY_NOT_READY": case "ECONOMY_LOCKED": case "SECURE_TRANSPORT_REQUIRED": return false;
            }
            Dictionary<string, object> receipt = null;
            object raw;
            if (response.TryGetValue("economyIntent", out raw)) receipt = raw as Dictionary<string, object>;
            string echoed = receipt == null ? StringField(response, "requestId") : StringField(receipt, "requestId");
            if (!string.Equals(echoed, requestId, StringComparison.Ordinal)) return false;
            if (BoolField(response, "retryable") || BoolField(response, "pending") ||
                BoolField(response, "retrySameIntent") || StringField(response, "outcome") == "unknown") return false;
            string status = receipt == null ? StringField(response, "intentStatus") : StringField(receipt, "status");
            if (status == "pending" || status == "uncertain" || status == "conflict") return false;
            bool committed = BoolField(response, "committed") || receipt != null && BoolField(receipt, "committed");
            if ((bool)ok) return committed;
            string outcome = StringField(response, "outcome");
            return status == "rejected" || status == "retired" || outcome == "rejected" || outcome == "denied" ||
                BoolField(response, "definitive") || BoolField(response, "terminal") ||
                committed && code == "ECONOMY_RECEIPT_RETIRED";
        }

        internal static string StringField(Dictionary<string, object> values, string key)
        {
            object value;
            return values != null && values.TryGetValue(key, out value) ? value as string ?? "" : "";
        }
        internal static bool BoolField(Dictionary<string, object> values, string key)
        {
            object value;
            return values != null && values.TryGetValue(key, out value) && value is bool && (bool)value;
        }
        internal static Dictionary<string, object> Failure(string code, string text, bool pending, string id)
        {
            Dictionary<string, object> result = new Dictionary<string, object> {
                { "ok", false }, { "code", code }, { "error", text }, { "economyIntentPending", pending }
            };
            if (id != null) result["requestId"] = id;
            return result;
        }
        internal static Dictionary<string, object> StorageFailure(string id)
        {
            return Failure("ECONOMY_JOURNAL_UNAVAILABLE", "The private transaction journal is unavailable. Restore journal access." + RetryAdvice + " Do not retry with a new request ID.", true, id);
        }
    }

    internal sealed class EconomyIntentRecord
    {
        internal readonly string Route, RequestId;
        internal readonly Dictionary<string, object> Args;
        internal readonly bool Completed;

        internal EconomyIntentRecord(string route, string id, Dictionary<string, object> args, bool completed)
        {
            if (id == null || !Regex.IsMatch(id, "^[A-Za-z0-9:_.-]{16,128}$", RegexOptions.CultureInvariant))
                throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Invalid durable request ID.");
            Route = route; RequestId = id; Args = EconomyIntentPolicy.Arguments(route, args); Completed = completed;
        }

        internal Dictionary<string, object> Encode()
        {
            return new Dictionary<string, object> { { "format", 1 }, { "route", Route }, { "requestId", RequestId }, { "args", Args }, { "completed", Completed } };
        }
        internal static EconomyIntentRecord Decode(Dictionary<string, object> values)
        {
            object format, args, completed;
            if (values == null || values.Count != 5 || !values.TryGetValue("format", out format) || !(format is int) || (int)format != 1 ||
                !values.TryGetValue("args", out args) || !(args is Dictionary<string, object>) ||
                !values.TryGetValue("completed", out completed) || !(completed is bool))
                throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "The transaction journal is invalid; do not replace it with a new request.");
            Dictionary<string, object> rawArgs = (Dictionary<string, object>)args;
            EconomyIntentRecord result = new EconomyIntentRecord(EconomyIntentPolicy.StringField(values, "route"),
                EconomyIntentPolicy.StringField(values, "requestId"), rawArgs, (bool)completed);
            if (rawArgs.Count != result.Args.Count)
                throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Unexpected data in the transaction journal.");
            return result;
        }
    }

    internal interface IEconomyIntentStore
    {
        IDisposable Acquire(string scope);
        EconomyIntentRecord Read(string scope);
        void Write(string scope, EconomyIntentRecord record);
    }

    internal sealed class EconomyIntentCoordinator
    {
        private readonly IEconomyIntentStore store;
        internal EconomyIntentCoordinator(IEconomyIntentStore store) { this.store = store; }

        internal Dictionary<string, object> Post(string scope, string route, Dictionary<string, object> payload,
            Func<string, Dictionary<string, object>, Dictionary<string, object>> send)
        {
            EconomyIntentRecord current = null;
            try
            {
                EconomyIntentIdentity.ValidateScope(scope);
                Dictionary<string, object> args = EconomyIntentPolicy.Arguments(route, payload);
                using (store.Acquire(scope))
                {
                    current = store.Read(scope);
                    if (current != null && !current.Completed)
                    {
                        if (current.Route != route || !EconomyIntentPolicy.SameArguments(current.Args, args))
                            return EconomyIntentPolicy.Failure("ECONOMY_CLIENT_INTENT_CONFLICT", "An earlier transaction is unresolved." + EconomyIntentPolicy.RetryAdvice, true, current.RequestId);
                    }
                    else
                    {
                        current = new EconomyIntentRecord(route, "economy-" + Guid.NewGuid().ToString("N"), args, false);
                        store.Write(scope, current);
                    }
                    return SendAndResolve(scope, current, send);
                }
            }
            catch (EconomyIntentException error) { return EconomyIntentPolicy.Failure(error.Code, error.Message, true, current == null ? null : current.RequestId); }
            catch (IOException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (UnauthorizedAccessException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (CryptographicException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (System.Security.SecurityException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
        }

        internal Dictionary<string, object> Reconcile(string scope, Func<string, Dictionary<string, object>, Dictionary<string, object>> send)
        {
            EconomyIntentRecord current = null;
            try
            {
                EconomyIntentIdentity.ValidateScope(scope);
                using (store.Acquire(scope))
                {
                    current = store.Read(scope);
                    if (current == null || current.Completed)
                        return new Dictionary<string, object> { { "ok", true }, { "economyIntentPending", false } };
                    return SendAndResolve(scope, current, send);
                }
            }
            catch (EconomyIntentException error) { return EconomyIntentPolicy.Failure(error.Code, error.Message, true, current == null ? null : current.RequestId); }
            catch (IOException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (UnauthorizedAccessException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (CryptographicException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
            catch (System.Security.SecurityException) { return EconomyIntentPolicy.StorageFailure(current == null ? null : current.RequestId); }
        }

        private Dictionary<string, object> SendAndResolve(string scope, EconomyIntentRecord current,
            Func<string, Dictionary<string, object>, Dictionary<string, object>> send)
        {
            Dictionary<string, object> body = new Dictionary<string, object>(current.Args);
            body["requestId"] = current.RequestId;
            Dictionary<string, object> response;
            try { response = send(current.Route, body); }
            catch (Exception) { return EconomyIntentPolicy.Failure("ECONOMY_CLIENT_UNCERTAIN", "The transaction response was lost." + EconomyIntentPolicy.RetryAdvice, true, current.RequestId); }
            if (!EconomyIntentPolicy.Definitive(response, current.RequestId))
            {
                Dictionary<string, object> uncertain = response == null ? new Dictionary<string, object>() : new Dictionary<string, object>(response);
                uncertain["ok"] = false;
                if (!uncertain.ContainsKey("code")) uncertain["code"] = "ECONOMY_CLIENT_UNCERTAIN";
                string error = EconomyIntentPolicy.StringField(uncertain, "error");
                uncertain["error"] = (error.Length == 0 ? "The transaction is not confirmed." : error) + EconomyIntentPolicy.RetryAdvice;
                uncertain["economyIntentPending"] = true;
                uncertain["requestId"] = current.RequestId;
                return uncertain;
            }
            // Completion itself is durable. A crash before this write must replay the same ID.
            store.Write(scope, new EconomyIntentRecord(current.Route, current.RequestId, current.Args, true));
            Dictionary<string, object> result = new Dictionary<string, object>(response);
            result["economyIntentPending"] = false;
            return result;
        }
    }

    internal sealed class EconomyIntentFileStore : IEconomyIntentStore
    {
        private static readonly byte[] Header = Encoding.ASCII.GetBytes("DSEI1");
        private readonly string directory;
        private bool directoryReady;
        internal EconomyIntentFileStore(string directory) { this.directory = Path.GetFullPath(directory); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string existing, string destination, int flags);

        public IDisposable Acquire(string scope)
        {
            EconomyIntentIdentity.ValidateScope(scope);
            EnsurePrivateDirectory();
            string path = Path.Combine(directory, scope + ".lock");
            RejectReparse(path);
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        public EconomyIntentRecord Read(string scope)
        {
            string path = JournalPath(scope);
            RejectReparse(path);
            if (!File.Exists(path)) return null;
            byte[] encrypted;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < Header.Length + 1 || stream.Length > 65536)
                    throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "The transaction journal is truncated or oversized.");
                encrypted = new byte[(int)stream.Length - Header.Length];
                for (int i = 0; i < Header.Length; i++)
                    if (stream.ReadByte() != Header[i]) throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Invalid transaction journal format.");
                int offset = 0;
                while (offset < encrypted.Length)
                {
                    int read = stream.Read(encrypted, offset, encrypted.Length - offset);
                    if (read == 0) throw new IOException("Truncated transaction journal.");
                    offset += read;
                }
            }
            byte[] plain = ProtectedData.Unprotect(encrypted, Entropy(scope), DataProtectionScope.CurrentUser);
            try
            {
                JavaScriptSerializer json = Serializer();
                Dictionary<string, object> values;
                try { values = json.DeserializeObject(Encoding.UTF8.GetString(plain)) as Dictionary<string, object>; }
                catch (ArgumentException) { throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Unreadable transaction journal."); }
                catch (InvalidOperationException) { throw new EconomyIntentException("ECONOMY_JOURNAL_INVALID", "Unreadable transaction journal."); }
                return EconomyIntentRecord.Decode(values);
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        public void Write(string scope, EconomyIntentRecord record)
        {
            string path = JournalPath(scope), temporary = path + ".new";
            RejectReparse(path); RejectReparse(temporary);
            byte[] plain = Encoding.UTF8.GetBytes(Serializer().Serialize(record.Encode()));
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, Entropy(scope), DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain, 0, plain.Length); }
            using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(Header, 0, Header.Length);
                stream.Write(encrypted, 0, encrypted.Length);
                stream.Flush(true);
            }
            // Atomic Windows replacement with write-through, including first publication.
            if (!MoveFileEx(temporary, path, 0x1 | 0x8))
                throw new IOException("Cannot publish durable transaction journal.");
        }

        internal string JournalPath(string scope)
        {
            EconomyIntentIdentity.ValidateScope(scope);
            return Path.Combine(directory, scope + ".intent");
        }

        private void EnsurePrivateDirectory()
        {
            if (directoryReady) return;
            Directory.CreateDirectory(directory);
            RejectReparse(directory);
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                DirectorySecurity security = new DirectorySecurity();
                security.SetAccessRuleProtection(true, false);
                security.SetOwner(identity.User);
                security.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(directory, security);
            }
            directoryReady = true;
        }

        private static void RejectReparse(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Transaction storage must not redirect to another path.");
        }
        private static byte[] Entropy(string scope) { return Encoding.UTF8.GetBytes("DeathHand.EconomyIntent.v1|" + scope); }
        private static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 8 }; }
    }
}

