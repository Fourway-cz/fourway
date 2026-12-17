using FastEndpoints;
using Fourway.Core.Features.Common;
using Fourway.Core.Services;

namespace Fourway.Core.Features.Trips;

public record GetTripRequest([property: RouteParam] Guid Id);

/// <summary>
/// Vrátí celou trasu spoje podle jeho ID.
/// </summary>
public sealed class GetTrip(ITripRouteService tripRouteService)
    : Endpoint<GetTripRequest, TripResponse>
{
    public override void Configure()
    {
        Get("/trips/{id}");
        Version(1);
        AllowAnonymous();

        Summary(s =>
        {
            s.Summary = "Trasa spoje";
            s.Description =
                "Vrátí všechny zastávky spoje v pořadí jízdy. Časy jsou intervaly od půlnoci " +
                "provozního dne a mohou přesáhnout 24 hodin.";
            s.Response<TripResponse>(200, "Trasa spoje.");
            s.Response<ErrorResponse>(404, "Spoj nebyl nalezen.");
        });
    }

    public override async Task HandleAsync(GetTripRequest req, CancellationToken ct)
    {
        var trip = await tripRouteService.GetByIdAsync(req.Id, ct);

        if (trip is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        await Send.OkAsync(trip, cancellation: ct);
    }
}