namespace Fourway.Core.Infrastructure.Realtime;

public interface IRealtimeVehicleSnapshotStore
{
    Task<RealtimeVehicleSnapshot> GetAsync(CancellationToken cancellationToken);

    Task StoreAsync(
        RealtimeVehicleSnapshot snapshot,
        CancellationToken cancellationToken);

    Task<bool> MarkUnchangedAsync(
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken);

    Task<bool> MarkFailedAsync(
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken);
}
