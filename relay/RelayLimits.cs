namespace OpenRailed.Relay;

public sealed record RelayLimits(int MaxConnections = 64, int MaxPerAddress = 8,
    int MaxSessionQueueBytes = 8 * 1024 * 1024, long MaxQueuedBytes = 32 * 1024 * 1024,
    long MaxIncomingBytes = 32 * 1024 * 1024, int HelloTimeoutMilliseconds = 5000, int IdleTimeoutMilliseconds = 35000, int SendTimeoutMilliseconds = 10000);
