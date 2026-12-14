using Fourway.Core.Services.RaptorJourneySearch.Algorithm;

namespace Fourway.Core.Services.RaptorJourneySearch;

public sealed class RaptorServiceOptions
{
    public int MaxCachedDays { get; set; } = 3;

    // Jak daleko do dalšího dne se berou ranní spoje po půlnoci.
    public int NextDayLookaheadSeconds { get; set; } = 6 * 3600;

    public RaptorOptions Raptor { get; set; } = new RaptorOptions();
}
