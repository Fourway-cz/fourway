using Fourway.Core.Infrastructure.Realtime;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Fourway.Core.Infrastructure.Realtime.Pid;

public sealed class PidRealtimePollingService(
    IRealtimeVehicleDataProvider provider,
    IRealtimeVehicleSnapshotStore snapshotStore,
    RealtimeSnapshotNotifier notifier,
    IOptions<PidRealtimeOptions> options,
    ILogger<PidRealtimePollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.AccessToken))
        {
            logger.LogWarning(
                "PID realtime polling is disabled because RealtimeData:Pid:AccessToken is not configured.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshSnapshotAsync(stoppingToken);
            await Task.Delay(
                TimeSpan.FromSeconds(options.Value.PollingIntervalSeconds),
                stoppingToken);
        }
    }

    private async Task RefreshSnapshotAsync(CancellationToken cancellationToken)
    {
        try
        {
            var current = await snapshotStore.GetAsync(cancellationToken);
            var result = await provider.FetchAsync(
                current.ProviderLastModified,
                cancellationToken);
            var checkedAt = DateTimeOffset.UtcNow;

            switch (result)
            {
                case RealtimeVehicleProviderUpdated updated:
                    await snapshotStore.StoreAsync(
                        new RealtimeVehicleSnapshot(
                            RealtimeSnapshotStatus.Fresh,
                            updated.ProviderTimestamp,
                            updated.LastModified,
                            checkedAt,
                            checkedAt,
                            updated.Vehicles),
                        cancellationToken);
                    notifier.Publish();
                    break;

                case RealtimeVehicleProviderUnchanged:
                    if (await snapshotStore.MarkUnchangedAsync(checkedAt, cancellationToken))
                    {
                        notifier.Publish();
                    }
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported realtime provider result: {result.GetType().Name}.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is HttpRequestException
                or InvalidDataException
                or InvalidProtocolBufferException
                or OperationCanceledException)
        {
            logger.LogWarning(exception, "Failed to refresh the PID realtime vehicle feed.");
            await MarkSnapshotStaleAsync(cancellationToken);
        }
        catch (RedisException exception)
        {
            logger.LogError(exception, "Failed to read or write the PID realtime snapshot in Redis.");
        }
    }

    private async Task MarkSnapshotStaleAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await snapshotStore.MarkFailedAsync(DateTimeOffset.UtcNow, cancellationToken))
            {
                notifier.Publish();
            }
        }
        catch (RedisException exception)
        {
            logger.LogError(exception, "Failed to mark the PID realtime snapshot as stale in Redis.");
        }
    }
}
