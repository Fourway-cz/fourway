namespace Fourway.Import.Pipeline;

public sealed record ImportSourceResult(
    string SourceName,
    int ProcessedPackages,
    int ImportedPackages,
    int SkippedPackages,
    int FailedPackages)
{
    public bool Succeeded => FailedPackages == 0;
}
