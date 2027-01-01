using System.Text.Json;
using System.Text.Json.Serialization;
using Fourway.Core.Infrastructure.Realtime.Pid;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Fourway.Core.Infrastructure.Realtime;

public sealed class RedisRealtimeVehicleSnapshotStore(
    IConnectionMultiplexer connectionMultiplexer,
    IOptions<PidRealtimeOptions> options) : IRealtimeVehicleSnapshotStore
{
    private const string SnapshotKey = "fourway:realtime:vehicles:pid:snapshot";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly IDatabase _database = connectionMultiplexer.GetDatabase();

    public async Task<RealtimeVehicleSnapshot> GetAsync(CancellationToken cancellationToken) =>
        ApplyFreshness(await GetStoredAsync(cancellationToken));

    private async Task<RealtimeVehicleSnapshot> GetStoredAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = await _database.StringGetAsync(SnapshotKey);

        try
        {
            return value.HasValue
                ? JsonSerializer.Deserialize<RealtimeVehicleSnapshot>((string)value!, SerializerOptions)
                    ?? RealtimeVehicleSnapshot.Unavailable()
                : RealtimeVehicleSnapshot.Unavailable();
        }
        catch (JsonException)
        {
            return RealtimeVehicleSnapshot.Unavailable();
        }
    }

    public async Task StoreAsync(
        RealtimeVehicleSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(snapshot, SerializerOptions);
        await _database.StringSetAsync(SnapshotKey, json);
    }

    public async Task<bool> MarkUnchangedAsync(
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken)
    {
        var current = await GetStoredAsync(cancellationToken);
        var updated = ApplyFreshness(current with
        {
            Status = current.RetrievedAt.HasValue
                ? RealtimeSnapshotStatus.Fresh
                : RealtimeSnapshotStatus.Unavailable,
            LastCheckedAt = checkedAt
        });
        await StoreAsync(updated, cancellationToken);
        return current.Status != updated.Status;
    }

    public async Task<bool> MarkFailedAsync(
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken)
    {
        var current = await GetStoredAsync(cancellationToken);
        var status = current.RetrievedAt.HasValue
            ? RealtimeSnapshotStatus.Stale
            : RealtimeSnapshotStatus.Unavailable;
        var changed = current.Status != status;

        await StoreAsync(current with
        {
            Status = status,
            LastCheckedAt = checkedAt
        }, cancellationToken);

        return changed;
    }

    private RealtimeVehicleSnapshot ApplyFreshness(RealtimeVehicleSnapshot snapshot)
    {
        if (snapshot.Status != RealtimeSnapshotStatus.Fresh)
        {
            return snapshot;
        }

        var staleAfter = TimeSpan.FromSeconds(options.Value.PollingIntervalSeconds * 2d);
        var now = DateTimeOffset.UtcNow;
        var checkedAt = snapshot.LastCheckedAt ?? snapshot.RetrievedAt;
        var checkIsFresh = checkedAt.HasValue
            && now - checkedAt.Value <= staleAfter;
        var providerIsFresh = !snapshot.ProviderTimestamp.HasValue
            || now - snapshot.ProviderTimestamp.Value <= staleAfter;

        return checkIsFresh && providerIsFresh
            ? snapshot
            : snapshot with { Status = RealtimeSnapshotStatus.Stale };
    }
}
