using System.Diagnostics;
using Fourway.Import.Configuration;
using Fourway.Import.Pipeline;
using Fourway.Import.Sources.Common;
using Microsoft.Extensions.Logging;

namespace Fourway.Import.Sources.Jdf;

public sealed class JdfImportSource(
    ImportOptions options,
    HttpArchiveDownloader downloader,
    JdfImportOrchestrator orchestrator,
    ILogger<JdfImportSource> logger) : IImportSource
{
    public string Name => "JDF";

    public async Task<ImportSourceResult> RunAsync(CancellationToken cancellationToken = default)
    {
        string? downloadedTempFile = null;
        var archivePath = options.LocalZipPath;

        try
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                var tempDir = options.TempDirectory ?? Path.GetTempPath();
                downloadedTempFile = Path.Combine(tempDir, $"jdf_{Guid.NewGuid():N}.zip");

                var downloadSw = Stopwatch.StartNew();
                archivePath = await downloader.DownloadAsync(options.JdfUrl, downloadedTempFile, cancellationToken);
                downloadSw.Stop();
                logger.LogInformation("Stahování trvalo {ElapsedSeconds:F1} s.", downloadSw.Elapsed.TotalSeconds);
            }
            else
            {
                logger.LogInformation("Používám lokální archiv: {ArchivePath}", archivePath);
            }

            if (!File.Exists(archivePath))
            {
                throw new FileNotFoundException($"Archiv '{archivePath}' neexistuje.", archivePath);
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
                    logger.LogInformation("Dočasný archiv byl smazán.");
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Dočasný archiv {ArchivePath} se nepodařilo smazat.", downloadedTempFile);
                }
            }
        }
    }
}
