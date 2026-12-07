using System.Diagnostics;
using System.Security.Cryptography;
using Fourway.Core.Models;
using Fourway.Import.Configuration;
using Fourway.Import.Persistence;
using Fourway.Import.Pipeline;
using Fourway.Import.Sources.Gtfs.Normalization;
using Fourway.Import.Sources.Gtfs.Parsing;
using Microsoft.Extensions.Logging;

namespace Fourway.Import.Sources.Gtfs;

/// <summary>
/// Orchestrátor importu statického GTFS feedu: archív -> parser ->
/// normalizér (jeden balíček na linku) -> bulk import do DB.
/// </summary>
public sealed class GtfsImportOrchestrator
{
    private readonly PostgresBulkImporter _bulkImporter;
    private readonly ImportOptions _options;
    private readonly ILogger<GtfsImportOrchestrator> _logger;
    private readonly GtfsFeedNormalizer _normalizer = new();

    public GtfsImportOrchestrator(
        PostgresBulkImporter bulkImporter,
        ImportOptions options,
        ILogger<GtfsImportOrchestrator> logger)
    {
        _bulkImporter = bulkImporter;
        _options = options;
        _logger = logger;
    }

    public async Task<ImportSourceResult> RunAsync(string archivePath, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("Inicializuji GTFS import z archivu: {ArchivePath}", archivePath);

        Guid? importRunId = null;
        if (!_options.DryRun)
        {
            importRunId = await _bulkImporter.StartImportRunAsync(Name, ct);
        }

        var processed = 0;
        var skipped = 0;
        var imported = 0;
        var errors = 0;
        long totalStops = 0;
        long totalRouteStops = 0;
        long totalTrips = 0;
        long totalStopTimes = 0;

        try
        {
            var feedHash = await ComputeFileHashAsync(archivePath, ct);
            var archiveName = Path.GetFileName(archivePath);

            await using (var fileStream = File.OpenRead(archivePath))
            using (var archiveStream = new MemoryStream())
            {
                await fileStream.CopyToAsync(archiveStream, ct);
                archiveStream.Position = 0;

                var feed = GtfsFeedParser.Parse(archiveStream, archiveName, feedHash);
                _logger.LogInformation(
                    "GTFS feed '{ArchiveName}' obsahuje {RouteCount} linek, {StopCount} zastávek, {TripCount} spojů, {StopTimeCount} časů zastavení.",
                    archiveName,
                    feed.Routes.Count,
                    feed.Stops.Count,
                    feed.Trips.Count,
                    feed.StopTimes.Count);

                var packages = _normalizer.Normalize(feed, archiveName, feedHash);
                _logger.LogInformation("Normalizováno {PackageCount} balíčků (po jedné na linku).", packages.Count);

                foreach (var package in packages)
                {
                    ct.ThrowIfCancellationRequested();
                    processed++;

                    try
                    {
                        if (_bulkImporter.IsHashAlreadyImported(package.FileHash))
                        {
                            skipped++;
                            continue;
                        }

                        totalStops += package.Stops.Count;
                        totalRouteStops += package.RouteStops.Count;
                        totalTrips += package.Trips.Count;
                        totalStopTimes += package.SourceStopTimeCount;

                        if (!_options.DryRun)
                        {
                            await _bulkImporter.ImportPackageAsync(package, importRunId, ct);
                        }
                        else
                        {
                            _logger.LogInformation(
                                "[DRY-RUN] Linka '{RouteName}' (licence {LicenseNumber}): zastávky {StopCount}, trasové body {RouteStopCount}, spoje {TripCount}, časy {StopTimeCount}.",
                                package.Route.Name,
                                package.Route.LicenseNumber,
                                package.Stops.Count,
                                package.RouteStops.Count,
                                package.Trips.Count,
                                package.SourceStopTimeCount);
                        }

                        imported++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        errors++;
                        _logger.LogError(
                            ex,
                            "Chyba při zpracování GTFS linky '{LicenseNumber}' ({RouteName}).",
                            package.Route.LicenseNumber,
                            package.Route.Name);
                    }
                }
            }

            sw.Stop();
            var result = new ImportSourceResult(Name, processed, imported, skipped, errors);
            _logger.LogInformation(
                "GTFS import dokončen za {Elapsed}. Balíčků: {Processed}, importováno: {Imported}, přeskočeno: {Skipped}, chyb: {Errors}.",
                FormatElapsed(sw.Elapsed),
                processed,
                imported,
                skipped,
                errors);
            _logger.LogInformation(
                "Zastávky: {Stops:N0}, zastávky v trasách: {RouteStops:N0}, spoje: {Trips:N0}, časy zastavení: {StopTimes:N0}.",
                totalStops,
                totalRouteStops,
                totalTrips,
                totalStopTimes);

            if (importRunId is Guid runId)
            {
                var status = errors == 0
                    ? ImportRunStatus.Succeeded
                    : imported + skipped > 0
                        ? ImportRunStatus.Partial
                        : ImportRunStatus.Failed;
                await _bulkImporter.CompleteImportRunAsync(
                    runId,
                    status,
                    processed,
                    imported,
                    skipped,
                    errors,
                    errors == 0 ? null : $"Chyby při zpracování {errors} GTFS linek.");
            }

            return result;
        }
        catch (Exception ex)
        {
            if (importRunId is Guid runId)
            {
                try
                {
                    await _bulkImporter.CompleteImportRunAsync(
                        runId,
                        imported + skipped > 0 ? ImportRunStatus.Partial : ImportRunStatus.Failed,
                        processed,
                        imported,
                        skipped,
                        errors,
                        ex.Message.Length > ImportRun.ErrorSummaryMaxLength
                            ? ex.Message[..ImportRun.ErrorSummaryMaxLength]
                            : ex.Message,
                        CancellationToken.None);
                }
                catch (Exception completionException)
                {
                    _logger.LogError(
                        completionException,
                        "Nepodařilo se zaznamenat selhání importního běhu {ImportRunId}.",
                        runId);
                }
            }

            throw;
        }
    }

    private const string Name = "GTFS";

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours} h {elapsed.Minutes} min {elapsed.Seconds} s"
            : $"{elapsed.Minutes} min {elapsed.Seconds} s";

    private static async Task<string> ComputeFileHashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hashBytes = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
