namespace Fourway.Import.Normalization;

public sealed record NormalizedRouteStop(
    int Sequence,
    int SourceStopNumber,
    IReadOnlyList<string> TariffZones,
    bool RequestStop);
