using System.Diagnostics;
using Fourway.Import.Configuration;
using Fourway.Import.Pipeline;
using Fourway.Import.Sources.Common;
using Microsoft.Extensions.Logging;

namespace Fourway.Import.Sources.Gtfs;

/// <summary>
/// Importní zdroj statického GTFS feedu (např. DPMHK z opendata.dpmhk.cz).
/// Stahuje ZIP archiv, pokud není zadána lokální cesta, a předává ho orchestrátoru.
/// </summary>
public sealed class GtfsImportSource(
    ImportOptions options,
    HttpArchiveDownloader downloader,
    GtfsImportOrchestrator orchestrator,
    ILogger<GtfsImportSource> logger) : IImportSource
{
    public string Name => "GTFS";

    public async Task<ImportSourceResult> RunAsync(CancellationToken cancellationToken = default)
    {
        string? downloadedTempFile = null;
        var archivePath = options.GtfsArchivePath;

        try
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                var tempDir = options.TempDirectory ?? Path.GetTempPath();
                downloadedTempFile = Path.Combine(tempDir, $"gtfs_{Guid.NewGuid():N}.zip");

                var downloadSw = Stopwatch.StartNew();
                archivePath = await downloader.DownloadAsync(options.GtfsUrl, downloadedTempFile, cancellationToken);
                downloadSw.Stop();
                logger.LogInformation("Stahování GTFS trvalo {ElapsedSeconds:F1} s.", downloadSw.Elapsed.TotalSeconds);
            }
            else
            {
                logger.LogInformation("Používám lokální GTFS archiv: {ArchivePath}", archivePath);
            }

            if (!File.Exists(archivePath))
            {
                throw new FileNotFoundException($"GTFS archiv '{archivePath}' neexistuje.", archivePath);
            }

            return await orchestrator.RunAsync(archivePath, cancellationToken);
        }
        finally
        {
            if (downloadedTempFile is not null && File.Exists(downloadedTempFile))
            {
                try
                {
                    File.Delete(downloadedTempFile);
                    logger.LogInformation("Dočasný GTFS archiv byl smazán.");
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Dočasný GTFS archiv {ArchivePath} se nepodařilo smazat.", downloadedTempFile);
                }
            }
        }
    }
}
