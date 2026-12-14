namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

public sealed class RaptorOptions
{
    public int MaxRounds { get; set; } = 8;
    public int DefaultTransferSeconds { get; set; } = 180;
    public int MaxTravelSeconds { get; set; } = 24 * 3600;

    //Nechat jen když povolí šéfik
    public int MaxWalkSeconds { get; set; } = 15 * 60;
}
