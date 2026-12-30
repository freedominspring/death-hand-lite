using System.Collections.Generic;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly HashSet<string> receivedWorldEvents = new HashSet<string>();
        private readonly Queue<string> receivedWorldEventOrder = new Queue<string>();

        private bool AcceptMultiplayerEvent(NativeWorldEvent item)
        {
            if (NetworkDeathmatchActive && item.Type.StartsWith("dm_", System.StringComparison.Ordinal)) return false;
            if (NetworkDeathmatchActive && (item.Type == "door" || item.Type == "prop" || item.Type == "window" ||
                item.Type == "trap" || item.Type == "power" || item.Type == "barricade")) return false;
            // Polling and Socket.IO share server sequence IDs. Do not advance the
            // polling cursor here: it must still recover earlier missing events.
            if (item.Seq > 0)
            {
                string key = online.LobbyCode + ":" + item.Seq;
                if (!receivedWorldEvents.Add(key)) return false;
                receivedWorldEventOrder.Enqueue(key);
                while (receivedWorldEventOrder.Count > 4096)
                    receivedWorldEvents.Remove(receivedWorldEventOrder.Dequeue());
            }
            return string.IsNullOrEmpty(item.UserId) || item.UserId != profile.UserId;
        }
    }
}
