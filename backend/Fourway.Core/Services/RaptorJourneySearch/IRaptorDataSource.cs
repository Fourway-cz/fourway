using Fourway.Core.Models;

namespace Fourway.Core.Services.RaptorJourneySearch;

public interface IRaptorDataSource
{
    // Pořadí zastávek určuje jejich indexy v jízdním řádu.
    Task<IReadOnlyList<Stop>> GetStopsAsync(CancellationToken ct);

    // Časy jsou v sekundách od půlnoci; noční spoje mohou přesáhnout 86400.
    Task<IReadOnlyList<TripSchedule>> GetTripsAsync(DateOnly serviceDate, CancellationToken ct);

    Task<IReadOnlyList<StopTransfer>> GetTransfersAsync(CancellationToken ct)
    {
        return Task.FromResult<IReadOnlyList<StopTransfer>>(new List<StopTransfer>());
    }
}
