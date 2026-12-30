using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class NetworkMessageSecurityTests
    {
        private static int assertions;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

        internal static void Run()
        {
            assertions = 0;
            TestAnglesAndParsers();
            TestInbox();
            TestVoice();
            TestSmpAndAudioSelection();
            foreach (bool polling in new[] { false, true })
            {
                System.Net.HttpWebRequest request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:1/api/native/login");
                NativeHttpTransport.Configure(request, polling);
                Require(!request.AllowAutoRedirect, "authenticated transport allows redirect forwarding");
                request.Abort();
            }
            Console.WriteLine("Network message security PASS: " + assertions +
                " assertions; no game startup, network, profile writes or audio device access.");
        }

        private static void TestAnglesAndParsers()
        {
            // This is the old loop's non-progress condition, without running that loop.
            Require(1e100 - Math.PI * 2 == 1e100, "large-angle exploit premise changed");
            MethodInfo wrap = typeof(GameForm).GetMethod("WrapAngle", StaticPrivate);
            Stopwatch elapsed = Stopwatch.StartNew();
            double[] angles = { 0, Math.PI, -Math.PI, 3 * Math.PI, -3 * Math.PI,
                1e10, -1e10, 1e100, -1e100, double.MaxValue, -double.MaxValue,
                double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            for (int i = 0; i < 100; i++)
                foreach (double angle in angles)
                {
                    double value = (double)wrap.Invoke(null, new object[] { angle });
                    Require(!double.IsNaN(value) && value >= -Math.PI && value <= Math.PI, "angle escaped finite range");
                }
            Require(elapsed.ElapsedMilliseconds < 2000, "angle normalization exceeded offline time budget");
            Require((double)wrap.Invoke(null, new object[] { Math.PI }) == Math.PI &&
                (double)wrap.Invoke(null, new object[] { -Math.PI }) == -Math.PI, "angle boundary semantics changed");

            JavaScriptSerializer json = new JavaScriptSerializer();
            NativeServerResult received = null;
            int deliveries = 0;
            using (NativeSocketIoClient socket = new NativeSocketIoClient())
            {
                socket.ResultReceived = delegate(NativeServerResult result) { received = result; deliveries++; };
                MethodInfo handle = typeof(NativeSocketIoClient).GetMethod("HandleSocketEvent", BindingFlags.Instance | BindingFlags.NonPublic);
                Dictionary<string, object> snapshot = new Dictionary<string, object> {
                    { "userId", "offline-peer" }, { "username", "Peer" }, { "x", 3.0 }, { "y", 3.0 }, { "angle", 1e100 }, { "hp", 100 } };
                string body = json.Serialize(new object[] { "player:snapshot", snapshot });
                handle.Invoke(socket, new object[] { body });
                Require(deliveries == 1 && received.RemotePlayers[0].Angle == 1e100, "socket snapshot was not exercised");

                GameForm form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
                MethodInfo facing = typeof(GameForm).GetMethod("RemotePlayerFacingCamera", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(facing.Invoke(form, new object[] { received.RemotePlayers[0] }) is bool, "remote-facing sink failed");
                MethodInfo poll = typeof(NativeServerClient).GetMethod("ParseRemotePlayers", StaticPrivate);
                List<RemotePlayer> players = (List<RemotePlayer>)poll.Invoke(null, new object[] {
                    new Dictionary<string, object> { { "snapshots", new object[] { snapshot } } }, "snapshots" });
                Require(players.Count == 1 && facing.Invoke(form, new object[] { players[0] }) is bool, "poll snapshot facing failed");

                foreach (Type type in new[] { typeof(NativeSocketIoClient), typeof(NativeServerClient) })
                    foreach (object raw in new object[] { "NaN", "Infinity", "-Infinity", double.NaN,
                        double.PositiveInfinity, new Dictionary<string, object>(), new object[0] })
                    {
                        double value = (double)type.GetMethod("DoubleValue", StaticPrivate).Invoke(null,
                            new object[] { new Dictionary<string, object> { { "n", raw } }, "n", 7.0 });
                        Require(value == 7, "non-finite or structured numeric input reached " + type.Name);
                    }

                string[] malformed = { "", "[", "[1,{}]", "not-json",
                    "[\"chat:message\",{\"__type\":\"System.IO.FileInfo\",\"message\":\"ignored\"}]",
                    new string('[', 150) + new string(']', 150) };
                foreach (string invalid in malformed) handle.Invoke(socket, new object[] { invalid });
                int before = deliveries;
                handle.Invoke(socket, new object[] { body + new string(' ', NetworkMessageLimits.MaxSocketEventCharacters) });
                Require(deliveries == before, "oversized event was delivered");
                handle.Invoke(socket, new object[] { body.PadRight(NetworkMessageLimits.MaxSocketEventCharacters) });
                Require(deliveries == before + 1, "valid event at size limit was rejected");
                handle.Invoke(socket, new object[] { body });
                Require(deliveries == before + 2, "bad event poisoned subsequent valid traffic");
            }
            Console.WriteLine("Angles/parsing PASS: socket and poll snapshots reach the real facing sink; huge angles terminate, invalid events are isolated.");
        }

        private static void TestInbox()
        {
            NetworkMessageInbox inbox = new NetworkMessageInbox();
            int latest = -1, actions = 0;
            for (int i = 0; i < 10000; i++)
            {
                int value = i;
                Require(inbox.Post(delegate { latest = value; actions++; }, "player:one"), "coalesced snapshot rejected");
            }
            Require(inbox.Count == 1, "snapshots accumulated callbacks");
            for (int i = 1; i < NetworkMessageInbox.Capacity; i++)
                Require(inbox.Post(delegate { actions++; }, null), "event queue filled early");
            Require(!inbox.Post(delegate { actions++; }, null), "event queue exceeded its capacity");
            Require(inbox.Post(delegate { latest = 10000; actions++; }, "player:one"), "latest snapshot could not replace a full queue");
            inbox.Drain(16);
            Require(actions == 16 && latest == 10000 && inbox.Count == NetworkMessageInbox.Capacity - 16,
                "per-tick budget or snapshot coalescing failed");
            inbox.Drain(NetworkMessageInbox.Capacity);
            Require(inbox.Count == 0 && actions == NetworkMessageInbox.Capacity, "events lost during drain");

            Thread[] senders = new Thread[4];
            for (int i = 0; i < senders.Length; i++)
            {
                senders[i] = new Thread(delegate() {
                    for (int j = 0; j < 10000; j++) inbox.Post(delegate { Interlocked.Increment(ref actions); }, null);
                });
                senders[i].Start();
            }
            foreach (Thread sender in senders) Require(sender.Join(5000), "inbox producer blocked");
            Require(inbox.Count == NetworkMessageInbox.Capacity, "concurrent producers exceeded queue bound");
            inbox.Drain(NetworkMessageInbox.Capacity);
            Require(inbox.Count == 0 && actions == NetworkMessageInbox.Capacity * 2, "concurrent inbox accounting failed");
            Console.WriteLine("Inbox PASS: 10,000 snapshots coalesced, 40,000 concurrent events bounded to 128, drain limited to 16 per tick.");
        }

        private static void TestVoice()
        {
            byte[] pcm;
            Require(NetworkMessageLimits.TryDecodeVoice(Convert.ToBase64String(new byte[2880]), out pcm) && pcm.Length == 2880,
                "normal 180ms PCM rejected");
            Require(NetworkMessageLimits.TryDecodeVoice(Convert.ToBase64String(new byte[16000]), out pcm) && pcm.Length == 16000,
                "server maximum PCM rejected");
            foreach (string invalid in new[] { "", "!!!", "AA==", Convert.ToBase64String(new byte[16002]), new string(' ', 100000) })
                Require(!NetworkMessageLimits.TryDecodeVoice(invalid, out pcm) && pcm == null, "invalid voice decoded");
            Require(!NetworkMessageLimits.IsVoicePcm(new byte[16002]) && !NetworkMessageLimits.IsVoicePcm(new byte[3]),
                "native playback accepted oversized or misaligned PCM");
            using (NativeVoiceChat voice = new NativeVoiceChat())
            {
                voice.Play(new byte[16002]); voice.Play(new byte[3]); voice.Play(null);
                FieldInfo output = typeof(NativeVoiceChat).GetField("waveOut", BindingFlags.Instance | BindingFlags.NonPublic);
                Require((IntPtr)output.GetValue(voice) == IntPtr.Zero, "invalid PCM opened an audio device");
            }

            MethodInfo parse = typeof(NativeServerClient).GetMethod("ParseVoice", StaticPrivate);
            object[] rows = new object[1000];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new Dictionary<string, object> { { "seq", i + 1 }, { "audio", "AAA=" } };
            List<NativeVoiceChunk> chunks = (List<NativeVoiceChunk>)parse.Invoke(null,
                new object[] { new Dictionary<string, object> { { "voice", rows } } });
            Require(chunks.Count == NetworkMessageLimits.MaxVoiceChunks && chunks[0].Pcm.Length == 2, "voice batch bound failed");
            Console.WriteLine("Voice PASS: pre-decode, decoded-size, sample-alignment and 80-chunk bounds; invalid PCM never opens waveOut.");
        }

        private static void TestSmpAndAudioSelection()
        {
            object[] blocks = new object[4096];
            for (int i = 0; i < blocks.Length; i++) blocks[i] = 12;
            object[] chunks = new object[96];
            for (int i = 0; i < chunks.Length; i++)
                chunks[i] = new Dictionary<string, object> { { "x", i }, { "y", 0 }, { "z", 0 }, { "size", 16 },
                    { "generatorVersion", 3 }, { "biome", "plains" }, { "blocks", blocks } };
            JavaScriptSerializer json = new JavaScriptSerializer();
            string body = json.Serialize(new Dictionary<string, object> { { "chunks", chunks } });
            Require(body.Length > 1024 * 1024, "SMP fixture too small to guard against blanket response caps");
            Dictionary<string, object> payload = (Dictionary<string, object>)json.DeserializeObject(body);
            NativeServerResult result = new NativeServerResult();
            NativeServerClient.ApplyExplorationSmpPayload(payload, result);
            Require(result.SmpChunks.Count == 96 && result.SmpChunks[95].Blocks.Length == 4096 &&
                result.SmpChunks[95].Blocks[4095] == 12, "large SMP chunk response was truncated");

            GameForm form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
            typeof(GameForm).GetField("weapons", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, new Weapon[0]);
            MethodInfo sound = typeof(GameForm).GetMethod("WeaponSound", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(NativeWorldEvent) }, null);
            foreach (string name in new[] { "../../outside", "C:\\outside\\evil", "\" type waveaudio alias evil", "rifle", "smg", "shotgun" })
            {
                string selected = (string)sound.Invoke(form, new object[] { new NativeWorldEvent { WeaponIndex = -1, Message = name } });
                Require(selected == "pistol" || selected == "shotgun" || selected == "smg" || selected == "rifle",
                    "remote audio selected an arbitrary path or command");
            }
            Console.WriteLine("SMP/audio PASS: " + body.Length + "-character 96-chunk payload preserved; remote shot names select fixed local sound IDs.");
        }

        private static void Require(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

