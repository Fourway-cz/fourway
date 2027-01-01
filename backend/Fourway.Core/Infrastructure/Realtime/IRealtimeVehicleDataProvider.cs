namespace Fourway.Core.Infrastructure.Realtime;

public interface IRealtimeVehicleDataProvider
{
    Task<RealtimeVehicleProviderResult> FetchAsync(
        DateTimeOffset? ifModifiedSince,
        CancellationToken cancellationToken);
}

public abstract record RealtimeVehicleProviderResult(DateTimeOffset? LastModified);

public sealed record RealtimeVehicleProviderUpdated(
    DateTimeOffset? LastModified,
    DateTimeOffset? ProviderTimestamp,
    List<RealtimeVehicle> Vehicles)
    : RealtimeVehicleProviderResult(LastModified);

public sealed record RealtimeVehicleProviderUnchanged(DateTimeOffset? LastModified)
    : RealtimeVehicleProviderResult(LastModified);
