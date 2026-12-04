using Microsoft.Extensions.Logging;

namespace Fourway.Import.Pipeline;

public sealed class ImportCoordinator(
    IEnumerable<IImportSource> sources,
    ILogger<ImportCoordinator> logger)
{
    public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
    {
        var succeeded = true;

        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogInformation("Spouštím import zdroje {SourceName}.", source.Name);

            var result = await source.RunAsync(cancellationToken);
            logger.LogInformation(
                "Zdroj {SourceName} dokončen. Balíčky: {Processed}, importováno: {Imported}, přeskočeno: {Skipped}, chyb: {Failed}.",
                result.SourceName,
                result.ProcessedPackages,
                result.ImportedPackages,
                result.SkippedPackages,
                result.FailedPackages);

            succeeded &= result.Succeeded;
        }

        return succeeded;
    }
}
