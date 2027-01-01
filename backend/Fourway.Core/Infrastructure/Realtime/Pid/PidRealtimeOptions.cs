namespace Fourway.Core.Infrastructure.Realtime.Pid;

public sealed class PidRealtimeOptions
{
    public const string SectionName = "RealtimeData:Pid";
    public const int MinimumPollingIntervalSeconds = 20;

    public string AccessToken { get; set; } = string.Empty;
    public int PollingIntervalSeconds { get; set; } = MinimumPollingIntervalSeconds;
}
