using Fourway.Core.Features.Trips;

namespace Fourway.Core.Services;

public interface ITripRouteService
{
    Task<TripResponse?> GetByIdAsync(Guid tripId, CancellationToken ct = default);
}