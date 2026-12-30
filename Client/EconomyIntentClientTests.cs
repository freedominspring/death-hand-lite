using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class EconomyIntentClientTests
    {
#if ECONOMY_INTENT_FIXTURES || ECONOMY_INTENT_ADAPTER_FIXTURES
        private static void Main() { Run(); }
#endif
        private const string BuyMiner = "/api/native/economy/buy-miner";
        private const string BuyCard = "/api/native/economy/buy-card";
        private const string SmpTown = "/api/native/exploration-smp/town-service";
        private const string SmpTravel = "/api/native/exploration-smp/fast-travel";

        internal static void Run()
        {
            CrashBeforeSend();
            LostResponse();
            CompletionWriteFailure();
            ConflictAndDeliberateRepeat();
            IdentityAndSecrets();
            ReplyProof();
            ArgumentValidation();
            SmpIntentFlow();
            EncryptedDiskAndWriterLock();
#if ECONOMY_INTENT_ADAPTER_FIXTURES
            PublicAdapter();
#endif
#if ECONOMY_INTENT_SMP_FIXTURES
            SmpMethodAdapter();
#endif
            Console.WriteLine("Economy intent PASS: crash/retry/restart, durable completion, conflict, account/host/code identity, committed/terminal-deny proofs, secret filtering, DPAPI, moved-folder recovery and writer locks. No production profiles, HTTP or GPU.");
        }

        private static void CrashBeforeSend()
        {
            MemoryStore store = new MemoryStore();
            int sent = 0;
            string scope = Scope("account-a");
            store.CrashAfterWrite = 1;
            Dictionary<string, object> result = new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            { sent++; return Success(body); });
            Require(!Ok(result) && sent == 0, "Mutation ran before journal publication.");
            EconomyIntentRecord saved = store.Read(scope);
            Require(saved != null && !saved.Completed, "Crash lost durable prepared intent.");
            string original = saved.RequestId;
            store.CrashAfterWrite = 0;
            result = new EconomyIntentCoordinator(store).Reconcile(scope, delegate(string route, Dictionary<string, object> body)
            {
                sent++;
                Require(route == BuyMiner && (string)body["requestId"] == original, "Restart replaced the prepared ID.");
                return Success(body);
            });
            Require(Ok(result) && sent == 1 && store.Read(scope).Completed, "Prepared request did not settle.");
        }

        private static void LostResponse()
        {
            MemoryStore store = new MemoryStore();
            HashSet<string> receipts = new HashSet<string>();
            int debits = 0, attempts = 0;
            string scope = Scope("account-a"), original = null;
            Func<string, Dictionary<string, object>, Dictionary<string, object>> server = delegate(string route, Dictionary<string, object> body)
            {
                attempts++;
                string id = (string)body["requestId"];
                if (original == null) original = id;
                if (receipts.Add(id)) debits++;
                Require(id == original, "Retry rotated a request ID.");
                if (attempts == 1) throw new IOException("fixture response loss after debit");
                return Success(body);
            };
            Dictionary<string, object> first = new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), server);
            Require(!Ok(first) && Pending(first) && debits == 1 && !store.Read(scope).Completed, "Uncertain result cleared intent.");
            Dictionary<string, object> retry = new EconomyIntentCoordinator(store).Reconcile(scope, server);
            Require(Ok(retry) && debits == 1 && attempts == 2 && store.Read(scope).RequestId == original, "Restart retry debited twice.");
            new EconomyIntentCoordinator(store).Reconcile(scope, server);
            Require(attempts == 2, "Automatic refresh replayed completed transaction.");
        }

        private static void CompletionWriteFailure()
        {
            MemoryStore store = new MemoryStore { FailBeforeWrite = 2 };
            string scope = Scope("account-a"), original = null;
            HashSet<string> receipts = new HashSet<string>();
            int debits = 0;
            Func<string, Dictionary<string, object>, Dictionary<string, object>> server = delegate(string route, Dictionary<string, object> body)
            {
                string id = (string)body["requestId"];
                if (original == null) original = id;
                if (receipts.Add(id)) debits++;
                return Success(body);
            };
            Dictionary<string, object> first = new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), server);
            Require(!Ok(first) && Pending(first) && debits == 1 && !store.Read(scope).Completed, "Completion-write failure falsely settled.");
            store.FailBeforeWrite = 0;
            Dictionary<string, object> result = new EconomyIntentCoordinator(store).Reconcile(scope, server);
            Require(Ok(result) && debits == 1 && store.Read(scope).RequestId == original, "Completion-write crash enabled another debit.");
            MemoryStore unavailable = new MemoryStore { FailBeforeWrite = 1 };
            int sends = 0;
            new EconomyIntentCoordinator(unavailable).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            { sends++; return Success(body); });
            Require(sends == 0, "Storage failure bypassed prepare-before-send.");
        }

        private static void ConflictAndDeliberateRepeat()
        {
            MemoryStore store = new MemoryStore();
            string scope = Scope("account-a"), original = null, next = null;
            int sends = 0;
            new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            {
                sends++; original = (string)body["requestId"]; return null;
            });
            Dictionary<string, object> conflict = new EconomyIntentCoordinator(store).Post(scope, BuyCard, Args("cardId", "card_rare"), delegate(string route, Dictionary<string, object> body)
            { sends++; return Success(body); });
            Require(Pending(conflict) && Code(conflict) == "ECONOMY_CLIENT_INTENT_CONFLICT" && sends == 1, "Conflicting intent sent while unresolved.");
            conflict = new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_other"), delegate(string route, Dictionary<string, object> body)
            { sends++; return Success(body); });
            Require(Pending(conflict) && sends == 1 && store.Read(scope).RequestId == original, "Changed arguments replaced pending intent.");
            new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            {
                sends++; Require((string)body["requestId"] == original, "Same-intent retry got new ID."); return Success(body);
            });
            new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            {
                sends++; next = (string)body["requestId"]; return Success(body);
            });
            Require(next != original && sends == 3, "Later deliberate identical purchase reused completed ID.");
            new EconomyIntentCoordinator(store).Reconcile(scope, delegate(string route, Dictionary<string, object> body)
            { sends++; return Success(body); });
            Require(sends == 3, "Read-only reconciliation created a new intent.");
        }

        private static void IdentityAndSecrets()
        {
            string first = EconomyIntentIdentity.Scope("account-a", "HTTP://LOCALHOST:3000/", "CODE-A");
            Require(first == EconomyIntentIdentity.Scope("account-a", "http://localhost:3000", "CODE-A"), "URL case/trailing slash split identity.");
            Require(EconomyIntentIdentity.Scope("account-a", "http://example.test:80", "") ==
                EconomyIntentIdentity.Scope("account-a", "http://example.test/", ""), "Default port split identity.");
            string otherAccount = EconomyIntentIdentity.Scope("account-b", "http://localhost:3000", "CODE-A");
            string otherHost = EconomyIntentIdentity.Scope("account-a", "http://localhost:3001", "CODE-A");
            string otherCode = EconomyIntentIdentity.Scope("account-a", "http://localhost:3000", "CODE-B");
            Require(first != otherAccount && first != otherHost && first != otherCode, "Account/host/code scopes collided.");
            Require(first != EconomyIntentIdentity.Scope("account-a", "http://localhost:3000/different", "CODE-A"), "Server base path ignored.");
            MemoryStore store = new MemoryStore();
            Dictionary<string, object> payload = Args("minerId", "miner_basic");
            payload["username"] = "sender-identity-SECRET";
            payload["userId"] = "forged-actor-SECRET";
            payload["token"] = "token-SECRET";
            payload["password"] = "password-SECRET";
            payload["serverCode"] = "code-SECRET";
            payload["identity"] = new Dictionary<string, object> { { "token", "nested-SECRET" } };
            payload["settingsSnapshot"] = new Dictionary<string, object> { { "password", "nested-password-SECRET" } };
            payload["requestId"] = "caller-chosen-request-SECRET";
            new EconomyIntentCoordinator(store).Post(first, BuyMiner, payload, delegate(string route, Dictionary<string, object> body)
            {
                Require(body.Count == 2 && !body.ContainsKey("token") && !body.ContainsKey("username"), "Auth fields leaked into operation arguments.");
                Dictionary<string, object> success = Success(body);
                success["profile"] = new Dictionary<string, object> { { "token", "receipt-token-SECRET" } };
                return success;
            });
            string encoded = store.Json[first];
            Require(encoded.IndexOf("SECRET", StringComparison.Ordinal) < 0 && encoded.IndexOf("profile", StringComparison.OrdinalIgnoreCase) < 0 &&
                encoded.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0 && encoded.IndexOf("password", StringComparison.OrdinalIgnoreCase) < 0 &&
                encoded.IndexOf("username", StringComparison.OrdinalIgnoreCase) < 0, "Identity/credentials/profile persisted.");
            int calls = 0;
            new EconomyIntentCoordinator(store).Post(otherAccount, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            { calls++; return null; });
            new EconomyIntentCoordinator(store).Reconcile(first, delegate(string route, Dictionary<string, object> body)
            { calls++; return Success(body); });
            Require(calls == 1 && !store.Read(otherAccount).Completed, "One account reconciled another's intent.");
            Require(!EconomyIntentIdentity.Matches(first, "account-b", "http://localhost:3000", "CODE-A"), "Identity switch not detected.");
            ExpectInvalid(delegate { EconomyIntentIdentity.Scope("", "http://localhost:3000", ""); });
            ExpectInvalid(delegate { EconomyIntentIdentity.Scope("account-a", "https://user:password@example.test", ""); });
            ExpectInvalid(delegate { EconomyIntentIdentity.Scope("account-a", "https://example.test/?token=secret", ""); });
        }

        private static void ReplyProof()
        {
            string id = "economy-0123456789abcdef0123456789abcdef";
            Require(!EconomyIntentPolicy.Definitive(null, id), "Null response terminal.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", true } }, id), "Uncorrelated success terminal.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", true }, { "requestId", id + "x" }, { "committed", true } }, id), "Wrong receipt ID terminal.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", "true" }, { "requestId", id } }, id), "Malformed success terminal.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", true }, { "requestId", id } }, id), "Uncommitted success terminal.");
            Require(EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", true }, { "requestId", id }, { "committed", true } }, id), "Matching committed success not terminal.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", true }, { "requestId", id }, { "committed", true }, { "outcome", "unknown" }, { "retrySameIntent", true } }, id), "Unknown post-commit I/O resolved intent.");
            Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", false }, { "requestId", id } }, id), "Unproved rejection cleared intent.");
            Require(EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", false }, { "requestId", id }, { "definitive", true } }, id), "Definitive rejection not terminal.");
            Require(EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", false }, { "requestId", id }, { "committed", false }, { "outcome", "denied" }, { "terminal", true }, { "error", "Purchase rejected." } }, id), "Safe terminal-deny envelope not recognized.");
            Require(EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", false },
                { "economyIntent", new Dictionary<string, object> { { "requestId", id }, { "status", "retired" } } } }, id), "Archived terminal receipt not recognized.");
            foreach (string code in new[] { "AUTH_FAILED", "ACCOUNT_AUTH_REQUIRED", "ECONOMY_INTENT_CONFLICT", "ECONOMY_RECEIPT_PENDING", "ECONOMY_DISABLED", "SECURE_TRANSPORT_REQUIRED" })
                Require(!EconomyIntentPolicy.Definitive(new Dictionary<string, object> { { "ok", false }, { "requestId", id }, { "definitive", true }, { "code", code } }, id), "Retryable/conflicting rejection cleared: " + code);
            MemoryStore store = new MemoryStore();
            string scope = Scope("account-a");
            new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "miner_basic"), delegate(string route, Dictionary<string, object> body)
            { return new Dictionary<string, object> { { "ok", true } }; });
            string original = store.Read(scope).RequestId;
            new EconomyIntentCoordinator(store).Reconcile(scope, delegate(string route, Dictionary<string, object> body)
            {
                Require((string)body["requestId"] == original, "Malformed acknowledgement rotated ID.");
                return new Dictionary<string, object> { { "ok", false }, { "requestId", original }, { "intentStatus", "rejected" }, { "error", "fixture insufficient balance" } };
            });
            Require(store.Read(scope).Completed, "Definitive rejection blocked future deliberate purchases.");
        }

        private static void ArgumentValidation()
        {
            Dictionary<string, object> amount = new Dictionary<string, object> { { "toUsername", "fixture-recipient" }, { "amountGold", 1.25m } };
            Require((string)EconomyIntentPolicy.Arguments("/api/native/economy/send-gold", amount)["amountGold"] == "1.25", "Money used locale/float precision.");
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(BuyMiner, Args("minerId", new Dictionary<string, object> { { "password", "secret" } })); });
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(BuyMiner, Args("minerId", "../escape")); });
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments("/api/native/account/password", Args("password", "secret")); });
            Dictionary<string, object> unexpected = Args("minerId", "miner_basic"); unexpected["quantity"] = 2;
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(BuyMiner, unexpected); });
            amount["amountGold"] = double.NaN;
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments("/api/native/economy/send-gold", amount); });
            ExpectInvalid(delegate { EconomyIntentIdentity.ValidateScope("../escape"); });
            Dictionary<string, object> corrupt = new Dictionary<string, object> {
                { "format", 1 }, { "route", BuyMiner }, { "requestId", "economy-0123456789abcdef" }, { "args", Args("minerId", "miner_basic") }, { "completed", false }, { "profile", "secret" }
            };
            ExpectInvalid(delegate { EconomyIntentRecord.Decode(corrupt); });
        }


        private static void SmpIntentFlow()
        {
            foreach (string route in new[] { SmpTown, SmpTravel })
            {
                Dictionary<string, object> args = route == SmpTown ? new Dictionary<string, object> {
                    { "entityId", "smp_npc:-12:34:healer" }, { "serviceId", "field_medicine" }
                } : SmpTravelArgs();
                args["token"] = "fixture-smp-secret"; args["username"] = "fixture-smp-identity";
                Dictionary<string, object> expected = EconomyIntentPolicy.Arguments(route, args);
                MemoryStore store = new MemoryStore { CrashAfterWrite = 1 };
                string scope = Scope("smp-fixture"), original = null; int calls = 0, effects = 0;
                Func<string, Dictionary<string, object>, Dictionary<string, object>> server = delegate(string path, Dictionary<string, object> body)
                {
                    calls++;
                    Require(path == route && (string)body["requestId"] == original, "SMP retry replaced route or ID.");
                    Require(EconomyIntentPolicy.SameArguments(expected, EconomyIntentPolicy.Arguments(path, body)), "SMP retry changed exact arguments.");
                    if (calls == 1) { effects++; throw new IOException("fixture response lost after paid SMP effect"); }
                    if (calls == 2) return new Dictionary<string, object> { { "ok", false }, { "code", "ECONOMY_DISABLED" },
                        { "requestId", original }, { "definitive", true }, { "error", "Economy paused." } };
                    if (calls == 3) return new Dictionary<string, object> { { "ok", true }, { "committed", true }, { "requestId", original + "-foreign" } };
                    if (calls == 4) return new Dictionary<string, object> { { "ok", true }, { "requestId", original } };
                    Dictionary<string, object> acknowledgment = Success(body);
                    acknowledgment["economyIntent"] = new Dictionary<string, object> { { "requestId", original }, { "committed", true }, { "status", "committed" } };
                    return acknowledgment;
                };
                Dictionary<string, object> result = new EconomyIntentCoordinator(store).Post(scope, route, args, server);
                Require(Pending(result) && calls == 0, "SMP sent before durable prepare.");
                original = store.Read(scope).RequestId; store.CrashAfterWrite = 0;
                string saved = store.Json[scope];
                Require(!saved.Contains("fixture-smp-secret") && !saved.Contains("fixture-smp-identity"), "SMP journal persisted transport secrets/identity.");
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    result = new EconomyIntentCoordinator(store).Reconcile(scope, server);
                    Require(!Ok(result) && Pending(result) && store.Read(scope).RequestId == original && !store.Read(scope).Completed,
                        "Lost/paused/unproved SMP reply resolved or replaced original intent.");
                    Require(EconomyIntentPolicy.StringField(result, "error").Contains("same action") &&
                        EconomyIntentPolicy.StringField(result, "error").Contains("reconcile"), "SMP recovery advice requires an inaccessible farm.");
                }
                Dictionary<string, object> changed = new Dictionary<string, object>(args);
                if (route == SmpTown) changed["serviceId"] = "other_service"; else changed["x"] = -12001;
                result = new EconomyIntentCoordinator(store).Post(scope, route, changed, server);
                Require(Code(result) == "ECONOMY_CLIENT_INTENT_CONFLICT" && Pending(result) && calls == 4 &&
                    store.Read(scope).RequestId == original, "Different SMP arguments sent a replacement intent.");
                result = new EconomyIntentCoordinator(store).Reconcile(scope, server);
                Require(Ok(result) && !Pending(result) && effects == 1 && calls == 5 && store.Read(scope).Completed, "Matching SMP receipt did not settle once.");
                new EconomyIntentCoordinator(store).Reconcile(scope, server);
                Require(calls == 5, "Completed SMP action automatically replayed.");
                string next = null;
                new EconomyIntentCoordinator(store).Post(scope, route, args, delegate(string path, Dictionary<string, object> body) {
                    next = (string)body["requestId"]; return Success(body);
                });
                Require(next != original, "Deliberate SMP action reused a completed ID.");
                MemoryStore deniedStore = new MemoryStore();
                result = new EconomyIntentCoordinator(deniedStore).Post(scope, route, args, delegate(string path, Dictionary<string, object> body) {
                    return new Dictionary<string, object> { { "ok", false }, { "requestId", body["requestId"] },
                        { "terminal", true }, { "definitive", true }, { "outcome", "rejected" }, { "sideEffects", false } };
                });
                Require(!Ok(result) && !Pending(result) && deniedStore.Read(scope).Completed, "Safe SMP denial retained a resolved intent.");
            }
            Dictionary<string, object> travel = SmpTravelArgs();
            Dictionary<string, object> canonical = EconomyIntentPolicy.Arguments(SmpTravel, travel);
            Require((string)canonical["x"] == "-12000" && (string)canonical["method"] == "score_points", "SMP signed coordinates/aliases not canonical.");
            foreach (object bad in new object[] { 1.5m, 2147483648L, "1.5", "--1", true })
            {
                travel["x"] = bad; ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(SmpTravel, travel); });
            }
            travel["x"] = int.MinValue; travel["z"] = int.MaxValue;
            canonical = EconomyIntentPolicy.Arguments(SmpTravel, travel);
            Require((string)canonical["x"] == "-2147483648" && (string)canonical["z"] == "2147483647", "SMP integer boundary changed.");
            travel["method"] = "magic"; ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(SmpTravel, travel); });
            ExpectInvalid(delegate { EconomyIntentPolicy.Arguments(SmpTravel + "/quote", SmpTravelArgs()); });
            Console.WriteLine("Paid SMP intent PASS: two routes, exact signed coordinates, aliases, prepare/crash/retry, paused/unproved receipts, conflict, matching commit/denial and action/reconcile advice.");
        }

        private static Dictionary<string, object> SmpTravelArgs()
        {
            return new Dictionary<string, object> { { "x", "-012000" }, { "y", 64 }, { "z", 96 }, { "method", " MONEY " } };
        }

        private static void EncryptedDiskAndWriterLock()
        {
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-economy-intent-fixture-" + Guid.NewGuid().ToString("N"));
            string scope = Scope("account-disk");
            try
            {
                EconomyIntentFileStore store = new EconomyIntentFileStore(directory);
                string original = null;
                new EconomyIntentCoordinator(store).Post(scope, BuyMiner, Args("minerId", "private_asset"), delegate(string route, Dictionary<string, object> body)
                { original = (string)body["requestId"]; return null; });
                byte[] bytes = File.ReadAllBytes(store.JournalPath(scope));
                string encrypted = Encoding.UTF8.GetString(bytes);
                Require(!encrypted.Contains("private_asset") && !encrypted.Contains(original) && !encrypted.Contains("account-disk") &&
                    !encrypted.Contains("localhost") && !encrypted.Contains("CODE"), "Journal is not DPAPI protected.");
                EconomyIntentFileStore restarted = new EconomyIntentFileStore(directory);
                using (restarted.Acquire(scope))
                {
                    Require(restarted.Read(scope).RequestId == original, "Encrypted journal did not survive restart.");
                    bool blocked = false;
                    try { using (new EconomyIntentFileStore(directory).Acquire(scope)) { } }
                    catch (IOException) { blocked = true; }
                    Require(blocked, "Concurrent writer acquired same account journal.");
                    int blockedSends = 0;
                    Dictionary<string, object> locked = new EconomyIntentCoordinator(new EconomyIntentFileStore(directory)).Post(scope, BuyMiner, Args("minerId", "private_asset"), delegate(string route, Dictionary<string, object> body)
                    { blockedSends++; return Success(body); });
                    Require(!Ok(locked) && blockedSends == 0 && restarted.Read(scope).RequestId == original, "Writer contention sent another mutation or replaced its ID.");
                }
                string other = Scope("another-account");
                using (restarted.Acquire(other))
                {
                    File.Copy(restarted.JournalPath(scope), restarted.JournalPath(other));
                    bool blocked = false;
                    try { restarted.Read(other); }
                    catch (System.Security.Cryptography.CryptographicException) { blocked = true; }
                    Require(blocked, "DPAPI journal copy crossed account entropy boundary.");
                }
                string moved = directory + "-moved";
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string oldPath = Path.GetFullPath(directory), newPath = Path.GetFullPath(moved);
                Require(oldPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) && newPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(oldPath).StartsWith("dead-signal-economy-intent-fixture-", StringComparison.Ordinal) &&
                    Path.GetFileName(newPath).StartsWith("dead-signal-economy-intent-fixture-", StringComparison.Ordinal), "Fixture move escaped temporary workspace.");
                Directory.Move(oldPath, newPath);
                directory = newPath;
                restarted = new EconomyIntentFileStore(directory);
                using (restarted.Acquire(scope)) Require(restarted.Read(scope).RequestId == original, "Moving the install's data folder changed its pending ID.");
                Dictionary<string, object> settled = new EconomyIntentCoordinator(restarted).Reconcile(scope, delegate(string route, Dictionary<string, object> body)
                { Require((string)body["requestId"] == original, "Disk retry changed request ID."); return Success(body); });
                Require(Ok(settled), "Disk retry did not complete.");
                using (restarted.Acquire(scope)) Require(restarted.Read(scope).Completed, "Completion not persisted.");
                byte[] bad = File.ReadAllBytes(restarted.JournalPath(scope)); bad[0] ^= 1;
                File.WriteAllBytes(restarted.JournalPath(scope), bad);
                int sends = 0;
                Dictionary<string, object> corrupt = new EconomyIntentCoordinator(new EconomyIntentFileStore(directory)).Post(scope, BuyMiner, Args("minerId", "private_asset"), delegate(string route, Dictionary<string, object> body)
                { sends++; return Success(body); });
                Require(!Ok(corrupt) && sends == 0, "Corrupt journal was discarded and replaced with a new mutation.");
            }
            finally
            {
                string full = Path.GetFullPath(directory);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).StartsWith("dead-signal-economy-intent-fixture-", StringComparison.Ordinal) && Directory.Exists(full))
                    Directory.Delete(full, true);
            }
        }

        private sealed class MemoryStore : IEconomyIntentStore
        {
            internal readonly Dictionary<string, string> Json = new Dictionary<string, string>();
            internal int Writes, FailBeforeWrite, CrashAfterWrite;
            public IDisposable Acquire(string scope) { return new Lease(); }
            public EconomyIntentRecord Read(string scope)
            {
                string value;
                return Json.TryGetValue(scope, out value) ? EconomyIntentRecord.Decode(new JavaScriptSerializer().DeserializeObject(value) as Dictionary<string, object>) : null;
            }
            public void Write(string scope, EconomyIntentRecord record)
            {
                Writes++;
                if (Writes == FailBeforeWrite) throw new IOException("fixture write failure");
                Json[scope] = new JavaScriptSerializer().Serialize(record.Encode());
                if (Writes == CrashAfterWrite) throw new IOException("fixture crash after flushed publication");
            }
        }
#if ECONOMY_INTENT_ADAPTER_FIXTURES
        private static void PublicAdapter()
        {
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-economy-adapter-fixture-" + Guid.NewGuid().ToString("N"));
            string originalRoot = Profile.FixtureRoot;
            try
            {
                Profile.FixtureRoot = directory;
                Profile profile = new Profile {
                    ProfileId = "", UserId = "fixture-immutable-account", Username = "fixture-sender",
                    Token = "fixture-live-token-SECRET", ServerUrl = "http://192.168.1.20:3000",
                    ServerCode = "fixture-code", TrustedLanOrigin = "http://192.168.1.20:3000"
                };
                int mutations = 0, states = 0; string original = null;
                NativeServerClient.FixturePost = delegate(Profile snapshot, string route, Dictionary<string, object> body)
                {
                    Require(snapshot.TrustedLanOrigin == profile.TrustedLanOrigin && snapshot.ProfileId == "", "Frozen sender dropped LAN consent or relied on ProfileId.");
                    Require((string)body["userId"] == profile.UserId && (string)body["token"] == profile.Token, "Fresh live identity not supplied to transport.");
                    if (route == "/api/native/economy/state")
                    {
                        states++; Require(mutations == 2, "Farm state hid an unresolved original mutation.");
                        return new Dictionary<string, object> { { "ok", true }, { "economy", new Dictionary<string, object>() } };
                    }
                    mutations++; string id = (string)body["requestId"];
                    if (original == null) original = id;
                    Require(id == original, "Automatic farm refresh generated a new mutation ID.");
                    return mutations == 1 ? null : Success(body);
                };
                NativeServerClient client = new NativeServerClient(profile);
                Require(Profile.TransactionIntentDirectory == Path.Combine(directory, "transaction_intents"), "Intent storage detached from edition data.");
                Dictionary<string, object> pending = client.PostEconomyIntent(BuyMiner, Args("minerId", "miner_basic"));
                Require(Pending(pending) && states == 0, "Public mutation hid response loss.");
                Dictionary<string, object> state = new NativeServerClient(profile).ReconcileEconomyIntent();
                Require(Ok(state) && mutations == 2 && states == 1 && state.ContainsKey("economy"), "Public reconciliation did not return farm state.");
                new NativeServerClient(profile).ReconcileEconomyIntent();
                Require(mutations == 2 && states == 2, "Repeated automatic refresh purchased again.");
                Console.WriteLine("Economy adapter PASS: blank ProfileId, trusted LAN snapshot, current credentials, stable replay ID and automatic farm-state refresh.");
            }
            finally
            {
                NativeServerClient.FixturePost = null; Profile.FixtureRoot = originalRoot;
                string full = Path.GetFullPath(directory);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).StartsWith("dead-signal-economy-adapter-fixture-", StringComparison.Ordinal) && Directory.Exists(full))
                    Directory.Delete(full, true);
            }
        }
#endif

#if ECONOMY_INTENT_SMP_FIXTURES
        private static void SmpMethodAdapter()
        {
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-economy-smp-fixture-" + Guid.NewGuid().ToString("N"));
            string previousRoot = Profile.FixtureRoot;
            try
            {
                Profile.FixtureRoot = directory;
                Profile owner = new Profile { ProfileId = "", UserId = "fixture-smp-account", Username = "fixture-smp-owner",
                    Token = "fixture-smp-token", ServerUrl = "http://192.168.1.20:3000", ServerCode = "fixture-code",
                    TrustedLanOrigin = "http://192.168.1.20:3000" };
                int towns = 0, travels = 0, magic = 0; string townId = null, travelId = null;
                NativeServerClient.FixturePost = delegate(Profile snapshot, string route, Dictionary<string, object> body)
                {
                    if (route == SmpTown)
                    {
                        towns++; string id = (string)body["requestId"];
                        if (townId == null) townId = id;
                        Require(id == townId && (string)body["entityId"] == "smp_npc:-12:34:healer" &&
                            (string)body["serviceId"] == "field_medicine", "Actual town method changed prepared request.");
                        if (towns == 1) return null;
                        if (towns == 2) return new Dictionary<string, object> { { "ok", false }, { "requestId", id },
                            { "code", "ECONOMY_DISABLED" }, { "definitive", true }, { "error", "Economy paused." } };
                        Dictionary<string, object> reply = Success(body);
                        reply["townService"] = new Dictionary<string, object> { { "label", "Field medicine" }, { "outputSummary", "Field kit" } };
                        return reply;
                    }
                    Require(route == SmpTravel, "Actual SMP method sent wrong route.");
                    if ((string)body["method"] == "magic")
                    {
                        magic++; Require(!body.ContainsKey("requestId"), "Magic travel allocated an economy intent.");
                        return new Dictionary<string, object> { { "ok", true }, { "travelResult", new Dictionary<string, object> { { "method", "magic" } } } };
                    }
                    travels++; string paidId = (string)body["requestId"];
                    if (travelId == null) travelId = paidId;
                    Require(paidId == travelId && (string)body["method"] == "score_points" && (string)body["x"] == "-12000" &&
                        (string)body["y"] == "64" && (string)body["z"] == "96", "Actual paid method changed ID/coordinates/payment.");
                    if (travels == 1) return new Dictionary<string, object> { { "ok", false }, { "requestId", paidId },
                        { "code", "ECONOMY_DISABLED" }, { "definitive", true }, { "error", "Economy paused." } };
                    if (travels == 2) return new Dictionary<string, object> { { "ok", true }, { "requestId", "wrong-receipt-id" }, { "committed", true } };
                    Dictionary<string, object> result = Success(body);
                    result["travelResult"] = new Dictionary<string, object> { { "method", "score_points" } };
                    result["travelQuote"] = new Dictionary<string, object> { { "scorePointCost", 17 }, { "distance", 100 },
                        { "target", new Dictionary<string, object> { { "x", -12000 }, { "y", 64 }, { "z", 96 } } } };
                    return result;
                };
                NativeServerClient client = new NativeServerClient(owner);
                NativeServerResult response = client.ExplorationSmpTownService("smp_npc:-12:34:healer", "field_medicine");
                Require(!response.Ok && response.Error.Contains("same action") && client.FixtureApplications == 0, "Lost town response applied profile or hid recovery.");
                response = client.ExplorationSmpFastTravel(-12000, 64, 96, "money");
                Require(!response.Ok && travels == 0 && response.Error.Contains("reconcile"), "Pending town allowed replacement paid travel.");
                response = client.ExplorationSmpTownService("smp_npc:-12:34:healer", "field_medicine");
                Require(!response.Ok && response.ErrorCode == "ECONOMY_DISABLED" && client.FixtureApplications == 0, "Paused town response appeared committed.");
                response = client.ExplorationSmpTownService("smp_npc:-12:34:healer", "field_medicine");
                Require(response.Ok && response.QuickplayMessage == "Field medicine: Field kit." && client.FixtureApplications == 1, "Town response parsing or commit application failed.");
                foreach (string method in new[] { " MONEY ", "score", "score_points" })
                {
                    response = client.ExplorationSmpFastTravel(-12000, 64, 96, method);
                    if (travels < 3) Require(!response.Ok && client.FixtureApplications == 1, "Paused/foreign travel receipt applied profile.");
                    else Require(response.Ok && response.QuickplayMessage.Contains("-12000,64,96") &&
                        response.QuickplayMessage.Contains("17 Score Points") && client.FixtureApplications == 2, "Paid travel response parsing failed.");
                }
                response = client.ExplorationSmpFastTravel(1, 64, -2, null);
                Require(response.Ok && magic == 1 && response.QuickplayMessage.Contains("magic") && client.FixtureApplications == 3, "Magic travel behavior changed.");
                Console.WriteLine("Actual SMP client methods PASS: journal route registration, paid aliases/exact args, stable retry/conflict, paused/foreign receipt parsing, committed profile/message and unchanged magic Post.");
            }
            finally
            {
                NativeServerClient.FixturePost = null; Profile.FixtureRoot = previousRoot;
                string full = Path.GetFullPath(directory), temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(full).StartsWith("dead-signal-economy-smp-fixture-", StringComparison.Ordinal) && Directory.Exists(full))
                    Directory.Delete(full, true);
            }
        }
#endif

        private sealed class Lease : IDisposable { public void Dispose() { } }
        private static string Scope(string user) { return EconomyIntentIdentity.Scope(user, "http://localhost:3000", "fixture-code"); }
        private static Dictionary<string, object> Args(string key, object value) { return new Dictionary<string, object> { { key, value } }; }
        private static Dictionary<string, object> Success(Dictionary<string, object> body)
        { return new Dictionary<string, object> { { "ok", true }, { "requestId", body["requestId"] }, { "committed", true } }; }
        private static bool Ok(Dictionary<string, object> result) { return EconomyIntentPolicy.BoolField(result, "ok"); }
        private static bool Pending(Dictionary<string, object> result) { return EconomyIntentPolicy.BoolField(result, "economyIntentPending"); }
        private static string Code(Dictionary<string, object> result) { return EconomyIntentPolicy.StringField(result, "code"); }
        private static void ExpectInvalid(Action action)
        {
            bool invalid = false;
            try { action(); } catch (EconomyIntentException) { invalid = true; }
            Require(invalid, "Invalid input accepted.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }

#if ECONOMY_INTENT_ADAPTER_FIXTURES
    // Narrow host fixture type-checks the real sidecar methods without the giant game client.
    internal sealed partial class Profile
    {
        internal static string FixtureRoot;
        private static string DataDir { get { return FixtureRoot; } }
        public string ProfileId, UserId, Username, Token, ServerUrl, ServerCode, TrustedLanOrigin;
    }

    internal sealed partial class NativeServerClient
    {
        private readonly Profile profile;
        private readonly object requestLock = new object();
        private long nextProfileResponseOrder;
        internal static Func<Profile, string, Dictionary<string, object>, Dictionary<string, object>> FixturePost;
        public NativeServerClient(Profile profile) { this.profile = profile; }
        private Dictionary<string, object> IdentityPayload()
        {
            return new Dictionary<string, object> {
                { "username", profile.Username }, { "userId", profile.UserId }, { "token", profile.Token }, { "serverCode", profile.ServerCode }
            };
        }
        private Dictionary<string, object> Post(string route, Dictionary<string, object> body)
        {
            if (profile.TrustedLanOrigin != profile.ServerUrl)
                return new Dictionary<string, object> { { "ok", false }, { "code", "SECURE_TRANSPORT_REQUIRED" } };
            return FixturePost(profile, route, body);
        }

#if ECONOMY_INTENT_SMP_FIXTURES
        internal int FixtureApplications;
        private void ApplyProfileResponse(Dictionary<string, object> response) { FixtureApplications++; }
        private static NativeServerResult ResultFromResponse(Dictionary<string, object> response)
        {
            return new NativeServerResult { Ok = EconomyIntentPolicy.BoolField(response, "ok"),
                Error = EconomyIntentPolicy.StringField(response, "error"), ErrorCode = EconomyIntentPolicy.StringField(response, "code"),
                QuickplayMessage = EconomyIntentPolicy.StringField(response, "message") };
        }
        private static Dictionary<string, object> ObjectValue(Dictionary<string, object> values, string key)
        { object value; return values != null && values.TryGetValue(key, out value) ? value as Dictionary<string, object> : null; }
        private static string StringValue(Dictionary<string, object> values, string key) { return EconomyIntentPolicy.StringField(values, key); }
        private static string FirstNonEmpty(string first, string second) { return string.IsNullOrWhiteSpace(first) ? second : first; }
        private static int IntValue(Dictionary<string, object> values, string key, int fallback)
        { object value; return values != null && values.TryGetValue(key, out value) ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : fallback; }
        private static double DoubleValue(Dictionary<string, object> values, string key, double fallback)
        { object value; return values != null && values.TryGetValue(key, out value) ? Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) : fallback; }
#endif
    }
#endif

#if ECONOMY_INTENT_SMP_FIXTURES
    internal sealed class NativeServerResult
    {
        public bool Ok;
        public string Error, ErrorCode, QuickplayMessage;
    }
#endif
}

