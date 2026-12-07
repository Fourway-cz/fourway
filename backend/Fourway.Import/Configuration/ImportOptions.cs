namespace Fourway.Import.Configuration;

public sealed class ImportOptions
{
    public const string DefaultJdfUrl = "https://portal.cisjr.cz/pub/JDF/JDF.zip";
    public const string DefaultGtfsUrl = "https://opendata.dpmhk.cz/gtfs/gtfs.zip";

    public string JdfUrl { get; set; } = DefaultJdfUrl;

    public string GtfsUrl { get; set; } = DefaultGtfsUrl;

    public string? LocalZipPath { get; set; }

    public string? GtfsArchivePath { get; set; }

    /// <summary>Seznam aktivních zdrojů: "jdf", "gtfs" nebo oba oddělené čárkou.</summary>
    public string[] Sources { get; set; } = ["jdf", "gtfs"];

    public string? TempDirectory { get; set; }

    public bool DryRun { get; set; }

    public bool ResetDatabase { get; set; }

    public int BatchCommitSize { get; set; } = 100;
}
