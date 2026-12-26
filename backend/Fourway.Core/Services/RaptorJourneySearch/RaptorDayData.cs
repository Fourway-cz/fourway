using Fourway.Core.Services.RaptorJourneySearch.Algorithm;
using Fourway.Core.Services.RaptorJourneySearch.Mapping;

namespace Fourway.Core.Services;

internal sealed class RaptorDayData
{
    public Raptor Raptor { get; }
    public JourneyMapper Mapper { get; }
    public Dictionary<Guid, int> StopIndex { get; }

    public RaptorDayData(Raptor raptor, JourneyMapper mapper, Dictionary<Guid, int> stopIndex)
    {
        Raptor = raptor;
        Mapper = mapper;
        StopIndex = stopIndex;
    }
}
