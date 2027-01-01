using System.Runtime.CompilerServices;
using FastEndpoints;
using FluentValidation;
using Fourway.Core.Features.Common;
using Fourway.Core.Infrastructure.Realtime;

namespace Fourway.Core.Features.Realtime;

public sealed record StreamRealtimeVehiclesRequest(
    [property: QueryParam] string? BoundingBox);

public sealed class StreamRealtimeVehiclesValidator : Validator<StreamRealtimeVehiclesRequest>
{
    public StreamRealtimeVehiclesValidator()
    {
        RuleFor(request => request.BoundingBox)
            .NotEmpty()
            .Must(value => RealtimeBoundingBox.TryParse(value, out _))
            .WithMessage(
                "BoundingBox musí mít formát north_latitude,west_longitude,south_latitude,east_longitude.");
    }
}

public sealed class StreamRealtimeVehicles(
    IRealtimeVehicleSnapshotStore snapshotStore,
    RealtimeSnapshotNotifier notifier)
    : Endpoint<StreamRealtimeVehiclesRequest>
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(15);

    public override void Configure()
    {
        Get("/realtime/vehicles/stream");
        Version(1);
        AllowAnonymous();

        Summary(s =>
        {
            s.Summary = "Realtime polohy vozidel";
            s.Description =
                "Streamuje úplný snapshot vozidel uvnitř bounding boxu a jeho 10% paddingu.";
            s.Response(
                200,
                "SSE stream s úplnými snapshoty vozidel.",
                "text/event-stream; charset=utf-8");
            s.Response<ErrorResponse>(400, "Neplatný bounding box.");
        });
    }

    public override async Task HandleAsync(
        StreamRealtimeVehiclesRequest request,
        CancellationToken cancellationToken)
    {
        if (!RealtimeBoundingBox.TryParse(request.BoundingBox, out var bounds))
        {
            await Send.ErrorsAsync(cancellation: cancellationToken);
            return;
        }

        await Send.EventStreamAsync(
            GetSnapshotsAsync(bounds.WithPadding(), cancellationToken),
            cancellationToken);
    }

    private async IAsyncEnumerable<StreamItem> GetSnapshotsAsync(
        RealtimeBoundingBox bounds,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var subscription = notifier.Subscribe();
        var eventId = 0L;

        StreamItem SnapshotItem(RealtimeVehicleSnapshot snapshot) =>
            new((++eventId).ToString(), "snapshot", Filter(snapshot, bounds));

        StreamItem HeartbeatItem() =>
            new(
                (++eventId).ToString(),
                "heartbeat",
                new { Type = "heartbeat", CheckedAt = DateTimeOffset.UtcNow });

        yield return SnapshotItem(await snapshotStore.GetAsync(cancellationToken));

        while (true)
        {
            var available = false;
            var timedOut = false;

            using var heartbeatTimeout = CancellationTokenSource
                .CreateLinkedTokenSource(cancellationToken);
            heartbeatTimeout.CancelAfter(HeartbeatInterval);

            try
            {
                available = await subscription.Updates.WaitToReadAsync(heartbeatTimeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                timedOut = true;
            }

            if (timedOut)
            {
                yield return HeartbeatItem();
                continue;
            }

            if (!available)
            {
                yield break;
            }

            while (subscription.Updates.TryRead(out _))
            {
            }

            yield return SnapshotItem(await snapshotStore.GetAsync(cancellationToken));
        }
    }

    private static RealtimeVehicleSnapshot Filter(
        RealtimeVehicleSnapshot snapshot,
        RealtimeBoundingBox bounds) =>
        snapshot with
        {
            Vehicles = snapshot.Vehicles
                .Where(vehicle => bounds.Contains(vehicle.Latitude, vehicle.Longitude))
                .ToList()
        };
}
