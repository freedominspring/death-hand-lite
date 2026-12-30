namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private bool ClientOfflineProgressionAllowed()
        {
            return LocalJsonStore.IsLocalRun(currentRunId)
                || (string.IsNullOrEmpty(currentRunId) && !running && !onlineReady);
        }
    }
}
