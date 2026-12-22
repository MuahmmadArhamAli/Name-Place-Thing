namespace NamePlaceThing.Session
{
    public enum ConnectionStatus
    {
        Entry,
        Connecting,
        Connected,
        Leaving,
        Disconnected,
        Error,
        Admitting,
        Reconnecting,
        WaitingForHost,
        TransferringHost
    }
}
