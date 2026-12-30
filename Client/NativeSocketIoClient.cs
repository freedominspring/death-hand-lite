using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class NativeSocketIoClient : IDisposable
    {
        private const string ProtocolVersion = NativeServerClient.ProtocolVersion;
        private sealed class PendingAck
        {
            public readonly ManualResetEventSlim Signal = new ManualResetEventSlim(false);
            public Dictionary<string, object> Response;
        }

        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private readonly object sendLock = new object();
        private readonly object stateLock = new object();
        private readonly object snapshotLock = new object();
        private readonly Dictionary<int, PendingAck> pendingAcks = new Dictionary<int, PendingAck>();
        private readonly Random reconnectRandom = new Random();

        private Thread receiveThread;
        private string baseUrl = "";
        private string connectUsername = "";
        private string connectToken = "";
        private string sid = "";
        private int nextAckId;
        private int connectionGeneration;
        private int reconnectAttempt;
        private int pendingEmits;
        private Dictionary<string, object> pendingSnapshotPayload;
        private long lastSnapshotEmitTicks;
        private int pingIntervalMs = 25000;
        private int pingTimeoutMs = 20000;
        private long lastEnginePacketTicks;
        private CookieContainer cookies = new CookieContainer();
        private volatile bool stopRequested;
        private volatile bool socketOpen;
        private volatile bool authenticated;
        private volatile bool reconnectQueued;
        private int chatIndex;

        public Action<NativeServerResult> ResultReceived;
        public Action<NativeWorldEvent> WorldEventReceived;
        public Action<string> StatusReceived;

        public bool IsLive
        {
            get { return socketOpen && authenticated && !string.IsNullOrEmpty(sid) && !stopRequested; }
        }

        public void ConnectAsync(string serverUrl, string username, string token, bool allowPrivateLan = false)
        {
            Disconnect();
            if (!AccountTransportPolicy.AllowsSecrets(serverUrl, allowPrivateLan)) {
                Status("Use HTTPS for Internet session traffic; explicitly trust a private LAN before connecting.");
                return;
            }
            baseUrl = (serverUrl ?? "").TrimEnd('/');
            connectUsername = username ?? "";
            connectToken = token ?? "";
            cookies = new CookieContainer();
            reconnectAttempt = 0;
            reconnectQueued = false;
            stopRequested = false;
            int generation = Interlocked.Increment(ref connectionGeneration);
            ThreadPool.QueueUserWorkItem(delegate
            {
                ConnectLoop(generation);
            });
        }

        public void Disconnect()
        {
            stopRequested = true;
            socketOpen = false;
            authenticated = false;
            reconnectQueued = false;
            Interlocked.Increment(ref connectionGeneration);
            lock (stateLock)
            {
                sid = "";
                ClearPendingAcksLocked();
            }
        }

        public void Dispose()
        {
            Disconnect();
        }

        private void ConnectLoop(int generation)
        {
            while (IsCurrentGeneration(generation))
            {
                try
                {
                    reconnectQueued = false;
                    Connect(generation);
                    return;
                }
                catch (Exception ex)
                {
                    if (!IsCurrentGeneration(generation)) return;
                    DropConnection(true);
                    Status("Socket unavailable: " + CleanStatus(ex.Message));
                    int delayMs = NextReconnectDelayMs();
                    Status("Socket reconnecting in " + (delayMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "s");
                    if (!SleepWithStop(delayMs, generation)) return;
                }
            }
        }

        private void Connect(int generation)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) throw new InvalidOperationException("Server URL is empty.");
            DropConnection(false);
            Interlocked.Exchange(ref lastEnginePacketTicks, DateTime.UtcNow.Ticks);
            string handshake = EngineGet(null, 5000);
            foreach (string packet in SplitEnginePackets(handshake))
            {
                if (packet.Length > 0 && packet[0] == '0')
                {
                    Dictionary<string, object> info = DeserializeObject(packet.Substring(1));
                    lock (stateLock)
                    {
                        sid = StringValue(info, "sid");
                    }
                    pingIntervalMs = Math.Max(1000, IntValue(info, "pingInterval", pingIntervalMs));
                    pingTimeoutMs = Math.Max(1000, IntValue(info, "pingTimeout", pingTimeoutMs));
                }
            }
            if (string.IsNullOrEmpty(sid)) throw new InvalidOperationException("Socket handshake failed.");

            EnginePost("40", 5000);
            receiveThread = new Thread(new ThreadStart(delegate { ReceiveLoop(generation); }));
            receiveThread.IsBackground = true;
            receiveThread.Name = "DeadSignalSocket";
            receiveThread.Start();

            DateTime waitUntil = DateTime.UtcNow.AddMilliseconds(Math.Max(2500, pingTimeoutMs / 2));
            while (!socketOpen && DateTime.UtcNow < waitUntil && IsCurrentGeneration(generation))
            {
                Thread.Sleep(20);
            }
            if (!socketOpen) throw new InvalidOperationException("Socket namespace open timed out.");

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["username"] = connectUsername;
            payload["token"] = connectToken;
            payload["clientVersion"] = ProtocolVersion;
            payload["protocolVersion"] = ProtocolVersion;
            NativeServerResult result = AckEvent("auth:login", payload, 5000);
            if (!result.Ok) throw new InvalidOperationException(result.Error.Length == 0 ? "Socket auth failed." : result.Error);
            authenticated = true;
            reconnectAttempt = 0;
            reconnectQueued = false;
            Result(result);
            Status("Socket live (Engine.IO polling)");
        }

        private void ReceiveLoop(int generation)
        {
            while (IsCurrentGeneration(generation))
            {
                try
                {
                    int readTimeout = Math.Max(8000, pingIntervalMs + pingTimeoutMs + 3000);
                    string payload = EngineGet(sid, readTimeout);
                    foreach (string packet in SplitEnginePackets(payload))
                    {
                        HandleEnginePacket(packet, generation);
                    }
                }
                catch (WebException ex)
                {
                    if (!IsCurrentGeneration(generation)) return;
                    if (ShouldReconnectAfterReceiveError(ex))
                    {
                        ScheduleReconnect(generation, "transport timeout");
                        return;
                    }
                    Status("Socket receive: " + CleanStatus(ex.Message));
                    Thread.Sleep(250);
                }
                catch (Exception ex)
                {
                    if (IsCurrentGeneration(generation))
                    {
                        Status("Socket receive: " + ex.Message);
                        ScheduleReconnect(generation, "receive error");
                        return;
                    }
                }
            }
        }

        public NativeServerResult CreateSession(string mapId, string gameMode)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["mapId"] = mapId ?? "bunker";
            payload["gameMode"] = CleanGameMode(gameMode);
            return AckEvent("session:create", payload, 5000);
        }

        public NativeServerResult JoinSession(string lobbyCode)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["lobbyCode"] = lobbyCode;
            return AckEvent("session:join", payload, 5000);
        }

        public NativeServerResult SetSessionMap(string mapId, string gameMode)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["mapId"] = mapId ?? "bunker";
            payload["gameMode"] = CleanGameMode(gameMode);
            return AckEvent("session:map", payload, 5000);
        }

        public NativeServerResult StartSession(string mapId, string gameMode)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["mapId"] = mapId ?? "bunker";
            payload["gameMode"] = CleanGameMode(gameMode);
            return AckEvent("session:start", payload, 5000);
        }

        public NativeServerResult SetSessionPause(bool paused)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["paused"] = paused;
            return AckEvent("session:pause", payload, 5000);
        }

        public NativeServerResult LeaveSession()
        {
            return AckEvent("session:leave", new Dictionary<string, object>(), 5000);
        }

        public NativeServerResult Invite(string username)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["username"] = username;
            return AckEvent("session:invite", payload, 5000);
        }

        public NativeServerResult SendChat(string message)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["message"] = message;
            return AckEvent("chat:send", payload, 5000);
        }

        public NativeServerResult StartRun(string mapId, string lobbyCode, string gameMode, Dictionary<string, object> extra)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["client"] = "dead-signal-native-socket-1";
            payload["mapId"] = mapId ?? "bunker";
            payload["gameMode"] = CleanGameMode(gameMode);
            payload["lobbyCode"] = lobbyCode ?? "";
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> pair in extra) payload[pair.Key] = pair.Value;
            }
            return AckEvent("run:start", payload, 5000);
        }

        public NativeServerResult FinishRun(string runId, int score, int wave, int kills, double durationSeconds, string message, string mapId, string gameMode, Dictionary<string, object> extra)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["runId"] = runId;
            payload["mapId"] = Profile.NormalizeMapId(mapId);
            payload["gameMode"] = CleanGameMode(gameMode);
            payload["score"] = score;
            payload["wave"] = wave;
            payload["kills"] = kills;
            payload["durationSeconds"] = durationSeconds;
            payload["message"] = Profile.CleanLeaderboardMessage(message);
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> pair in extra) payload[pair.Key] = pair.Value;
            }
            return AckEvent("run:finish", payload, 6000);
        }

        private static string CleanGameMode(string value)
        {
            string clean = string.IsNullOrWhiteSpace(value) ? "horde_survival" : value.Trim().ToLowerInvariant();
            return clean == "deathmatch" ? "deathmatch" : "horde_survival";
        }

        public NativeServerResult UpdateLeaderboardMessage(string runId, string message)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["runId"] = runId ?? "";
            payload["message"] = Profile.CleanLeaderboardMessage(message);
            return AckEvent("leaderboard:message", payload, 5000);
        }

        public bool SendSnapshot(double x, double y, double angle, double pitch, double hp, double armor, int wave, int score, int weaponIndex, string stance, bool thirdPerson, Dictionary<string, object> presentation = null)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["x"] = x;
            payload["y"] = y;
            payload["angle"] = angle;
            payload["pitch"] = pitch;
            payload["hp"] = hp;
            payload["armor"] = armor;
            payload["wave"] = wave;
            payload["score"] = score;
            payload["weaponIndex"] = weaponIndex;
            payload["stance"] = stance;
            payload["thirdPerson"] = thirdPerson;
            if (presentation != null) payload["presentation"] = presentation;
            return QueueSnapshot(payload);
        }

        public bool SendShot(double x, double y, int wave, int weaponIndex, string weaponName)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["x"] = x;
            payload["y"] = y;
            payload["wave"] = wave;
            payload["weaponIndex"] = weaponIndex;
            payload["weapon"] = weaponName;
            return Emit("shot:fired", payload);
        }

        public bool SendWorldEvent(string type, double x, double y, int wave, int weaponIndex, string message)
        {
            FlushPendingSnapshot(true);
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["type"] = type;
            payload["x"] = x;
            payload["y"] = y;
            payload["wave"] = wave;
            payload["weaponIndex"] = weaponIndex;
            payload["message"] = message;
            return Emit("world:event", payload);
        }

        public bool SendWorldEvent(NativeWorldEvent item)
        {
            FlushPendingSnapshot(true);
            return Emit("world:event", WorldPayload(item));
        }

        public bool ClaimKill(double x, double y, int wave, string category, bool headshot, int weaponIndex = -1, string weaponId = "")
        {
            FlushPendingSnapshot(true);
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["seq"] = Environment.TickCount & 0x7fffffff;
            payload["x"] = x;
            payload["y"] = y;
            payload["wave"] = wave;
            payload["category"] = category;
            payload["headshot"] = headshot;
            payload["weaponIndex"] = weaponIndex;
            payload["weaponId"] = weaponId;
            return Emit("kill:claim", payload);
        }

        public bool CompleteWave(int wave)
        {
            FlushPendingSnapshot(true);
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["wave"] = wave;
            return Emit("wave:complete", payload);
        }

        private bool QueueSnapshot(Dictionary<string, object> payload)
        {
            lock (snapshotLock)
            {
                pendingSnapshotPayload = payload;
            }
            return FlushPendingSnapshot(false);
        }

        private bool FlushPendingSnapshot(bool force)
        {
            if (!IsLive) return false;
            long nowTicks = DateTime.UtcNow.Ticks;
            long lastTicks = Interlocked.Read(ref lastSnapshotEmitTicks);
            if (!force && lastTicks > 0)
            {
                double elapsedMs = TimeSpan.FromTicks(nowTicks - lastTicks).TotalMilliseconds;
                if (elapsedMs < 90.0) return true;
            }

            Dictionary<string, object> payload = null;
            lock (snapshotLock)
            {
                if (pendingSnapshotPayload == null) return true;
                payload = pendingSnapshotPayload;
                pendingSnapshotPayload = null;
            }
            Interlocked.Exchange(ref lastSnapshotEmitTicks, DateTime.UtcNow.Ticks);
            return Emit("player:snapshot", payload);
        }

        private NativeServerResult AckEvent(string eventName, Dictionary<string, object> payload, int timeoutMs)
        {
            if (!socketOpen && eventName != "auth:login") return ErrorResult("Socket is not connected.");
            int id = Interlocked.Increment(ref nextAckId);
            PendingAck waiter = new PendingAck();
            lock (stateLock) pendingAcks[id] = waiter;
            string packet = "42" + id.ToString(CultureInfo.InvariantCulture) + serializer.Serialize(new object[] { eventName, payload ?? new Dictionary<string, object>() });
            try
            {
                EnginePost(packet, timeoutMs);
                if (!waiter.Signal.Wait(timeoutMs))
                {
                    return ErrorResult("Socket ack timed out.");
                }
                return ResultFromResponse(waiter.Response ?? new Dictionary<string, object>());
            }
            catch (Exception ex)
            {
                return ErrorResult(ex.Message);
            }
            finally
            {
                lock (stateLock) pendingAcks.Remove(id);
                waiter.Signal.Dispose();
            }
        }

        private bool Emit(string eventName, Dictionary<string, object> payload)
        {
            if (!IsLive) return false;
            string packet;
            try
            {
                packet = "42" + serializer.Serialize(new object[] { eventName, payload ?? new Dictionary<string, object>() });
            }
            catch (Exception ex)
            {
                Status("Socket encode: " + ex.Message);
                return false;
            }

            bool lossy = eventName == "shot:fired" || eventName == "player:snapshot";
            int queued = Interlocked.CompareExchange(ref pendingEmits, 0, 0);
            if (lossy && queued > 6) return true;
            if (!lossy && queued > 24) return false;

            int generation = Thread.VolatileRead(ref connectionGeneration);
            Interlocked.Increment(ref pendingEmits);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    EnginePost(packet, lossy ? 900 : 1800);
                }
                catch (Exception ex)
                {
                    Status("Socket send: " + ex.Message);
                    ScheduleReconnect(generation, "send failed");
                }
                finally
                {
                    Interlocked.Decrement(ref pendingEmits);
                }
            });
            return true;
        }

        public void EmitAsync(string eventName, Dictionary<string, object> payload)
        {
            if (!Emit(eventName, payload))
            {
                ScheduleReconnect(Thread.VolatileRead(ref connectionGeneration), "send failed");
            }
        }

        private void HandleEnginePacket(string packet, int generation)
        {
            if (string.IsNullOrEmpty(packet)) return;
            Interlocked.Exchange(ref lastEnginePacketTicks, DateTime.UtcNow.Ticks);
            char type = packet[0];
            if (type == '2')
            {
                EnginePost("3", 2500);
                return;
            }
            if (type == '3' || type == '6')
            {
                return;
            }
            if (type == '4')
            {
                HandleSocketPacket(packet.Substring(1), generation);
                return;
            }
            if (type == '1')
            {
                ScheduleReconnect(generation, "server closed transport");
            }
        }

        private void HandleSocketPacket(string packet, int generation)
        {
            if (string.IsNullOrEmpty(packet)) return;
            char type = packet[0];
            if (type == '0')
            {
                socketOpen = true;
                Status("Socket connected");
                return;
            }
            if (type == '2')
            {
                HandleSocketEvent(packet.Substring(1));
                return;
            }
            if (type == '3')
            {
                HandleSocketAck(packet.Substring(1));
                return;
            }
            if (type == '1')
            {
                ScheduleReconnect(generation, "socket disconnected");
                return;
            }
            if (type == '4')
            {
                Status("Socket error: " + SocketErrorMessage(packet.Substring(1)));
                ScheduleReconnect(generation, "socket error");
            }
        }

        private void HandleSocketAck(string body)
        {
            int idx = 0;
            while (idx < body.Length && char.IsDigit(body[idx])) idx++;
            int id;
            if (!int.TryParse(body.Substring(0, idx), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
            string json = idx < body.Length ? body.Substring(idx) : "[]";
            object[] args = DeserializeArray(json);
            Dictionary<string, object> response = args.Length > 0 ? args[0] as Dictionary<string, object> : null;
            lock (stateLock)
            {
                PendingAck waiter;
                if (pendingAcks.TryGetValue(id, out waiter))
                {
                    waiter.Response = response ?? new Dictionary<string, object>();
                    waiter.Signal.Set();
                }
            }
        }

        private void HandleSocketEvent(string body)
        {
            // Socket events are small lobby messages; SMP chunk responses use HTTP.
            if (string.IsNullOrEmpty(body) || body.Length > NetworkMessageLimits.MaxSocketEventCharacters) return;
            int jsonStart = body.IndexOf('[');
            if (jsonStart < 0) return;
            object[] args;
            try { args = DeserializeArray(body.Substring(jsonStart)); }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            if (args.Length == 0) return;
            string eventName = args[0] as string ?? "";
            Dictionary<string, object> payload = args.Length > 1 ? args[1] as Dictionary<string, object> : null;
            payload = payload ?? new Dictionary<string, object>();

            if (eventName == "session:update")
            {
                NativeServerResult result = new NativeServerResult { Ok = true };
                result.Session = SessionFromPayload(payload);
                Result(result);
                return;
            }
            if (eventName == "server:hello")
            {
                Status("Socket server ready");
                return;
            }
            if (eventName == "connect_error" || eventName == "error")
            {
                Status("Socket error: " + FirstNonEmpty(StringValue(payload, "message"), StringValue(payload, "error"), eventName));
                return;
            }
            if (eventName == "session:invite")
            {
                NativeServerResult result = new NativeServerResult { Ok = true, Invites = new List<NativeInvite>() };
                result.Invites.Add(new NativeInvite { From = StringValue(payload, "from"), LobbyCode = StringValue(payload, "lobbyCode") });
                Result(result);
                return;
            }
            if (eventName == "friend:notify")
            {
                World(new NativeWorldEvent { Type = "notify", Message = StringValue(payload, "message") });
                return;
            }
            if (eventName == "chat:message")
            {
                NativeServerResult result = new NativeServerResult { Ok = true, Chat = new List<NativeChatLine>() };
                result.Chat.Add(new NativeChatLine { Index = Interlocked.Increment(ref chatIndex), Username = StringValue(payload, "username"), Message = StringValue(payload, "message") });
                Result(result);
                return;
            }
            if (eventName == "player:snapshot")
            {
                NativeServerResult result = new NativeServerResult { Ok = true, RemotePlayers = new List<RemotePlayer>() };
                result.RemotePlayers.Add(RemotePlayerFromPayload(payload));
                Result(result);
                return;
            }
            if (eventName == "shot:fired")
            {
                string weapon = StringValue(payload, "weapon");
                World(new NativeWorldEvent
                {
                    Seq = IntValue(payload, "seq", 0),
                    Type = "shot",
                    UserId = StringValue(payload, "userId"),
                    Username = StringValue(payload, "username"),
                    X = DoubleValue(payload, "x", 0),
                    Y = DoubleValue(payload, "y", 0),
                    Wave = IntValue(payload, "wave", 0),
                    WeaponIndex = IntValue(payload, "weaponIndex", -1),
                    Message = weapon,
                    Name = weapon
                });
                return;
            }
            if (eventName == "world:event")
            {
                World(WorldEventFromPayload(payload));
                return;
            }
            if (eventName == "wave:state")
            {
                World(new NativeWorldEvent { Type = "wave_state", Wave = IntValue(payload, "wave", 1), Message = "Wave " + IntValue(payload, "wave", 1).ToString(CultureInfo.InvariantCulture) });
            }
        }

        private string EngineGet(string currentSid, int timeoutMs)
        {
            string url = SocketUrl(currentSid);
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            ConfigureRequest(request, timeoutMs);
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                return reader.ReadToEnd();
            }
        }

        private void EnginePost(string packet, int timeoutMs)
        {
            lock (sendLock)
            {
                if (stopRequested) return;
                string url = SocketUrl(sid);
                byte[] bytes = Encoding.UTF8.GetBytes(packet);
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "POST";
                request.ContentType = "text/plain;charset=UTF-8";
                ConfigureRequest(request, timeoutMs);
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.ContentLength = bytes.Length;
                using (Stream stream = request.GetRequestStream())
                {
                    stream.Write(bytes, 0, bytes.Length);
                }
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                }
            }
        }

        private void ConfigureRequest(HttpWebRequest request, int timeoutMs)
        {
            NativeHttpTransport.Configure(request, true);
            request.Accept = "*/*";
            request.CookieContainer = cookies;
            request.KeepAlive = true;
            request.UserAgent = "DeadSignalNative/1.0 Socket.IO-compat";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            try { request.ServicePoint.Expect100Continue = false; }
            catch { }
            try { request.Headers["Origin"] = OriginHeader(); }
            catch { }
            try { request.Headers["X-Dead-Signal-Native"] = "1"; }
            catch { }
        }

        private void DropConnection(bool failAcks)
        {
            socketOpen = false;
            authenticated = false;
            lock (stateLock)
            {
                sid = "";
                if (failAcks) ClearPendingAcksLocked();
            }
        }

        private void ClearPendingAcksLocked()
        {
            foreach (PendingAck ack in pendingAcks.Values) ack.Signal.Set();
            pendingAcks.Clear();
        }

        private bool IsCurrentGeneration(int generation)
        {
            return !stopRequested && Thread.VolatileRead(ref connectionGeneration) == generation;
        }

        private void ScheduleReconnect(int generation, string reason)
        {
            if (!IsCurrentGeneration(generation)) return;
            lock (stateLock)
            {
                if (reconnectQueued) return;
                reconnectQueued = true;
            }
            DropConnection(true);
            int delayMs = NextReconnectDelayMs();
            Status("Socket reconnecting: " + CleanStatus(reason));
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (!SleepWithStop(delayMs, generation)) return;
                ConnectLoop(generation);
            });
        }

        private bool SleepWithStop(int delayMs, int generation)
        {
            int remaining = Math.Max(0, delayMs);
            while (remaining > 0)
            {
                if (!IsCurrentGeneration(generation)) return false;
                int step = Math.Min(remaining, 100);
                Thread.Sleep(step);
                remaining -= step;
            }
            return IsCurrentGeneration(generation);
        }

        private int NextReconnectDelayMs()
        {
            lock (stateLock)
            {
                reconnectAttempt++;
                int capped = Math.Min(6, reconnectAttempt);
                int delay = Math.Min(10000, 500 * (1 << Math.Max(0, capped - 1)));
                return delay + reconnectRandom.Next(0, 250);
            }
        }

        private bool ShouldReconnectAfterReceiveError(WebException ex)
        {
            if (ex.Status == WebExceptionStatus.ConnectFailure ||
                ex.Status == WebExceptionStatus.NameResolutionFailure ||
                ex.Status == WebExceptionStatus.SendFailure ||
                ex.Status == WebExceptionStatus.ReceiveFailure ||
                ex.Status == WebExceptionStatus.ConnectionClosed ||
                ex.Status == WebExceptionStatus.TrustFailure)
            {
                return true;
            }
            HttpWebResponse response = ex.Response as HttpWebResponse;
            if (response != null)
            {
                int code = (int)response.StatusCode;
                if (code == 400 || code == 401 || code == 403 || code == 404 || code >= 500) return true;
            }
            long ticks = Interlocked.Read(ref lastEnginePacketTicks);
            if (ticks <= 0) return true;
            double ageMs = Math.Max(0.0, (DateTime.UtcNow.Ticks - ticks) / (double)TimeSpan.TicksPerMillisecond);
            return ageMs > Math.Max(5000, pingIntervalMs + pingTimeoutMs + 2000);
        }

        private string OriginHeader()
        {
            try
            {
                Uri uri = new Uri(baseUrl);
                return uri.GetLeftPart(UriPartial.Authority);
            }
            catch
            {
                return baseUrl;
            }
        }

        private string SocketErrorMessage(string body)
        {
            try
            {
                Dictionary<string, object> payload = DeserializeObject(body);
                return FirstNonEmpty(StringValue(payload, "message"), StringValue(payload, "error"), body);
            }
            catch
            {
                return body ?? "";
            }
        }

        private static string CleanStatus(string text)
        {
            if (string.IsNullOrEmpty(text)) return "transport issue";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private string SocketUrl(string currentSid)
        {
            string url = baseUrl + "/socket.io/?EIO=4&transport=polling&t=" + Uri.EscapeDataString(DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(currentSid)) url += "&sid=" + Uri.EscapeDataString(currentSid);
            return url;
        }

        private static string[] SplitEnginePackets(string payload)
        {
            return (payload ?? "").Split(new[] { '\x1e' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private Dictionary<string, object> DeserializeObject(string json)
        {
            return serializer.DeserializeObject(json) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        private object[] DeserializeArray(string json)
        {
            return serializer.DeserializeObject(json) as object[] ?? new object[0];
        }

        private void Result(NativeServerResult result)
        {
            Action<NativeServerResult> handler = ResultReceived;
            if (handler != null) handler(result);
        }

        private void World(NativeWorldEvent item)
        {
            Action<NativeWorldEvent> handler = WorldEventReceived;
            if (handler != null) handler(item);
        }

        private void Status(string text)
        {
            Action<string> handler = StatusReceived;
            if (handler != null) handler(text);
        }

        private static NativeServerResult ErrorResult(string message)
        {
            return new NativeServerResult { Ok = false, Error = message ?? "Socket error." };
        }

        private static NativeServerResult ResultFromResponse(Dictionary<string, object> response)
        {
            NativeServerResult result = new NativeServerResult();
            result.Ok = BoolValue(response, "ok");
            result.Accepted = BoolValue(response, "accepted");
            result.QuickplayQueued = BoolValue(response, "queued") || BoolValue(response, "quickplayQueued");
            result.QuickplayMessage = StringValue(response, "message");
            result.Error = StringValue(response, "error");
            result.RunId = StringValue(response, "runId");
            if (ObjectValue(response, "profile") != null) result.ProfileResponse = response;
            Dictionary<string, object> session = ObjectValue(response, "session");
            if (session != null) result.Session = SessionFromPayload(session);
            result.Friends = ParseFriends(response, "friends");
            result.Incoming = ParseFriends(response, "incoming");
            result.Outgoing = ParseFriends(response, "outgoing");
            result.Leaderboard = ParseLeaderboard(response);
            return result;
        }

        private static NativeSessionInfo SessionFromPayload(Dictionary<string, object> session)
        {
            NativeSessionInfo info = new NativeSessionInfo();
            info.Id = StringValue(session, "id");
            info.LobbyCode = StringValue(session, "lobbyCode");
            info.HostUserId = StringValue(session, "hostUserId");
            info.Status = StringValue(session, "status");
            info.MapId = Profile.NormalizeMapId(StringValue(session, "mapId"));
            info.GameMode = CleanGameMode(StringValue(session, "gameMode"));
            info.StartNonce = StringValue(session, "startNonce");
            info.Paused = BoolValue(session, "paused");
            info.PausedByUserId = StringValue(session, "pausedByUserId");
            info.PausedByUsername = StringValue(session, "pausedByUsername");
            info.CurrentWave = IntValue(session, "currentWave", 1);
            info.Quickplay = BoolValue(session, "quickplay");
            info.MatchStartAt = StringValue(session, "matchStartAt");
            info.StartInSeconds = IntValue(session, "startInSeconds", 0);
            info.MaxPlayers = Math.Max(1, IntValue(session, "maxPlayers", 4));
            info.Players = ParsePlayers(session, "players");
            return info;
        }

        private static RemotePlayer RemotePlayerFromPayload(Dictionary<string, object> payload)
        {
            RemotePlayer player = new RemotePlayer();
            player.Id = StringValue(payload, "userId");
            player.Username = StringValue(payload, "username");
            player.Character = IntValue(payload, "character", 0);
            player.X = DoubleValue(payload, "x", 0);
            player.Y = DoubleValue(payload, "y", 0);
            player.Angle = DoubleValue(payload, "angle", 0);
            player.Pitch = DoubleValue(payload, "pitch", 0);
            player.Hp = DoubleValue(payload, "hp", 100);
            player.Armor = DoubleValue(payload, "armor", 0);
            player.Score = IntValue(payload, "score", 0);
            player.WeaponIndex = IntValue(payload, "weaponIndex", 0);
            player.Stance = StringValue(payload, "stance");
            player.LastSeen = DateTime.UtcNow;
            ThirdPersonNetworkPacket.Attach(player, payload);
            return player;
        }

        private static NativeWorldEvent WorldEventFromPayload(Dictionary<string, object> payload)
        {
            return new NativeWorldEvent
            {
                Seq = IntValue(payload, "seq", 0),
                Type = StringValue(payload, "type"),
                UserId = StringValue(payload, "userId"),
                Username = StringValue(payload, "username"),
                TargetUserId = FirstNonEmpty(StringValue(payload, "targetUserId"), StringValue(payload, "targetId")),
                X = DoubleValue(payload, "x", 0),
                Y = DoubleValue(payload, "y", 0),
                Wave = IntValue(payload, "wave", 0),
                Index = IntValue(payload, "index", -1),
                WeaponIndex = IntValue(payload, "weaponIndex", -1),
                Cost = IntValue(payload, "cost", 0),
                Action = StringValue(payload, "action"),
                Message = FirstNonEmpty(StringValue(payload, "message"), StringValue(payload, "name"), StringValue(payload, "weapon"), StringValue(payload, "label"), StringValue(payload, "category")),
                Name = FirstNonEmpty(StringValue(payload, "name"), StringValue(payload, "weapon")),
                Label = StringValue(payload, "label"),
                Room = StringValue(payload, "room"),
                PickupType = StringValue(payload, "pickupType"),
                Category = StringValue(payload, "category"),
                Perk = StringValue(payload, "perk"),
                EnemyId = StringValue(payload, "enemyId"),
                Open = BoolValue(payload, "open"),
                HasOpen = payload.ContainsKey("open"),
                On = BoolValue(payload, "on"),
                HasOn = payload.ContainsKey("on"),
                Active = BoolValue(payload, "active"),
                HasActive = payload.ContainsKey("active"),
                Headshot = BoolValue(payload, "headshot"),
                AmmoOnly = BoolValue(payload, "ammoOnly"),
                HasAmmoOnly = payload.ContainsKey("ammoOnly"),
                Hp = DoubleValue(payload, "hp", 0),
                HasHp = payload.ContainsKey("hp"),
                Damage = DoubleValue(payload, "damage", 0)
            };
        }

        private static Dictionary<string, object> WorldPayload(NativeWorldEvent item)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            item = item ?? new NativeWorldEvent();
            if (item.Seq > 0) payload["seq"] = item.Seq;
            if (!string.IsNullOrEmpty(item.RunId)) payload["runId"] = item.RunId;
            payload["type"] = item.Type ?? "";
            if (!string.IsNullOrEmpty(item.TargetUserId)) payload["targetUserId"] = item.TargetUserId;
            payload["x"] = item.X;
            payload["y"] = item.Y;
            payload["wave"] = item.Wave;
            if (item.WeaponIndex >= 0 || item.NoWeaponMastery) payload["weaponIndex"] = item.WeaponIndex;
            if (!string.IsNullOrEmpty(item.WeaponId)) payload["weaponId"] = item.WeaponId;
            if (item.NoCombatProgression) payload["noCombatProgression"] = true;
            if (!string.IsNullOrEmpty(item.Message)) payload["message"] = item.Message;
            if (item.Index >= 0) payload["index"] = item.Index;
            if (item.Cost > 0) payload["cost"] = item.Cost;
            if (!string.IsNullOrEmpty(item.Action)) payload["action"] = item.Action;
            if (!string.IsNullOrEmpty(item.Name))
            {
                payload["name"] = item.Name;
                if (item.Type == "wallbuy" || item.Type == "shot") payload["weapon"] = item.Name;
            }
            if (!string.IsNullOrEmpty(item.Label)) payload["label"] = item.Label;
            if (!string.IsNullOrEmpty(item.Room)) payload["room"] = item.Room;
            if (!string.IsNullOrEmpty(item.PickupType)) payload["pickupType"] = item.PickupType;
            if (!string.IsNullOrEmpty(item.Category)) payload["category"] = item.Category;
            if (!string.IsNullOrEmpty(item.Perk)) payload["perk"] = item.Perk;
            if (!string.IsNullOrEmpty(item.EnemyId)) payload["enemyId"] = item.EnemyId;
            if (item.HasOpen) payload["open"] = item.Open;
            if (item.HasOn) payload["on"] = item.On;
            if (item.HasActive) payload["active"] = item.Active;
            if (item.Headshot) payload["headshot"] = true;
            if (item.HasAmmoOnly) payload["ammoOnly"] = item.AmmoOnly;
            if (item.HasHp) payload["hp"] = item.Hp;
            if (item.Damage > 0.0) payload["damage"] = item.Damage;
            return payload;
        }

        private static List<NativePlayerInfo> ParsePlayers(Dictionary<string, object> source, string key)
        {
            List<NativePlayerInfo> list = new List<NativePlayerInfo>();
            foreach (Dictionary<string, object> item in ArrayObjects(source, key))
            {
                list.Add(new NativePlayerInfo
                {
                    Id = StringValue(item, "id"),
                    Username = StringValue(item, "username"),
                    Character = IntValue(item, "character", 0),
                    IsHost = BoolValue(item, "isHost")
                });
            }
            return list;
        }

        private static List<NativeFriendInfo> ParseFriends(Dictionary<string, object> source, string key)
        {
            List<NativeFriendInfo> list = new List<NativeFriendInfo>();
            foreach (Dictionary<string, object> item in ArrayObjects(source, key))
            {
                list.Add(new NativeFriendInfo { Id = StringValue(item, "id"), Username = StringValue(item, "username"), Level = IntValue(item, "level", 1), Xp = IntValue(item, "xp", 0) });
            }
            return list.Count == 0 ? null : list;
        }

        private static List<LeaderboardRow> ParseLeaderboard(Dictionary<string, object> source)
        {
            List<LeaderboardRow> list = new List<LeaderboardRow>();
            foreach (Dictionary<string, object> item in ArrayObjects(source, "rows"))
            {
                list.Add(new LeaderboardRow
                {
                    Username = StringValue(item, "username"),
                    Score = IntValue(item, "score", 0),
                    Wave = IntValue(item, "wave", 0),
                    Kills = IntValue(item, "kills", 0),
                    Level = IntValue(item, "level", 1),
                    Message = StringValue(item, "message")
                });
            }
            return list.Count == 0 ? null : list;
        }

        private static IEnumerable<Dictionary<string, object>> ArrayObjects(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) yield break;
            object[] arr = value as object[];
            if (arr == null) yield break;
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                if (item != null) yield return item;
            }
        }

        private static Dictionary<string, object> ObjectValue(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value)) return null;
            return value as Dictionary<string, object>;
        }

        private static string StringValue(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static int IntValue(Dictionary<string, object> source, string key, int fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double DoubleValue(Dictionary<string, object> source, string key, double fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            return NetworkMessageLimits.FiniteNumber(value, fallback);
        }

        private static bool BoolValue(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return false;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static string FirstNonEmpty(params string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrEmpty(values[i])) return values[i];
            }
            return "";
        }
    }
}









































































