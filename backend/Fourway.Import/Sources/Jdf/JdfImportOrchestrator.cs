using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Fourway.Core.Models;
using Fourway.Import.Configuration;
using Fourway.Import.Pipeline;
using Fourway.Import.Persistence;
using Fourway.Import.Sources.Jdf.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;
using Microsoft.Extensions.Logging;

namespace Fourway.Import.Sources.Jdf;

public sealed class JdfImportOrchestrator
{
    private readonly PostgresBulkImporter _bulkImporter;
    private readonly ImportOptions _options;
    private readonly ILogger<JdfImportOrchestrator> _logger;
    private readonly JdfPackageNormalizer _normalizer = new();

    public JdfImportOrchestrator(
        PostgresBulkImporter bulkImporter,
        ImportOptions options,
        ILogger<JdfImportOrchestrator> logger)
    {
        _bulkImporter = bulkImporter;
        _options = options;
        _logger = logger;
    }

    public async Task<ImportSourceResult> RunAsync(string outerZipPath, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("Inicializuji import z archivu: {ArchivePath}", outerZipPath);

        if (!_options.DryRun)
        {
            if (_options.ResetDatabase)
            {
                _logger.LogInformation("Mažu databázi (--reset)...");
                await _bulkImporter.ResetDatabaseAsync(ct);
                _logger.LogInformation("Databáze vyprázdněna.");
            }

            await _bulkImporter.InitializeAsync(ct);
        }
        else
        {
            _logger.LogInformation("[DRY-RUN] Režim simulace aktivní (databáze se neotevírá).");
        }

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
            using var outerZip = ZipFile.OpenRead(outerZipPath);
            var totalEntries = outerZip.Entries.Count(e => e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            if (totalEntries == 0)
            {
                throw new InvalidDataException("Vnější JDF archiv neobsahuje žádné vnitřní ZIP balíčky.");
            }
            _logger.LogInformation("Archiv obsahuje {TotalEntries} vnitřních linek/ZIP souborů.", totalEntries);

            foreach (var entry in outerZip.Entries)
            {
                if (!entry.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                ct.ThrowIfCancellationRequested();
                processed++;
                string? fileHash = null;

                try
                {
                    fileHash = await ComputeEntryHashAsync(entry, ct);
                    if (_bulkImporter.IsHashAlreadyImported(fileHash))
                    {
                        skipped++;
                        _logger.LogDebug(
                            "Přeskakuji {EntryName}: balíček s hashem {FileHash} už byl dříve importován.",
                            entry.Name,
                            fileHash);
                        ReportProgress(processed, totalEntries, imported, skipped, errors, sw);
                        continue;
                    }

                    using var innerZipStream = new MemoryStream();
                    await using (var entryStream = entry.Open())
                    {
                        await entryStream.CopyToAsync(innerZipStream, ct);
                    }
                    innerZipStream.Position = 0;

                    using var innerArchive = new ZipArchive(innerZipStream, ZipArchiveMode.Read, leaveOpen: false);
                    var rawPackage = JdfPackageParser.Parse(innerArchive, entry.Name, fileHash);
                    var package = _normalizer.Normalize(rawPackage);

                    totalStops += package.Stops.Count;
                    totalRouteStops += package.RouteStops.Count;
                    totalTrips += package.Trips.Count;
                    totalStopTimes += package.SourceStopTimeCount;

                    if (!_options.DryRun)
                    {
                        await _bulkImporter.ImportPackageAsync(package, importRunId, ct);
                        _logger.LogDebug(
                            "Balíček {EntryName} importován (zastávky: {StopCount}, trasa: {RouteStopCount}, spoje: {TripCount}, časy: {StopTimeCount}, IDS: {IdsCount}).",
                            entry.Name,
                            package.Stops.Count,
                            package.RouteStops.Count,
                            package.Trips.Count,
                            package.SourceStopTimeCount,
                            package.RouteIdsInfo.Count);
                    }
                    else
                    {
                        var routeName = package.Route.Name;
                        _logger.LogInformation(
                            "[DRY-RUN] Úspěšně zpracován balíček: {ArchiveName} -> Linka: '{RouteName}' (Zastávky: {StopCount}, Trasa: {RouteStopCount}, Spoje: {TripCount}, Časy: {StopTimeCount}, IDS: {IdsCount})",
                            package.SourcePath,
                            routeName,
                            package.Stops.Count,
                            package.RouteStops.Count,
                            package.Trips.Count,
                            package.SourceStopTimeCount,
                            package.RouteIdsInfo.Count);
                    }

                    imported++;
                }
                catch (Exception ex)
                {
                    if (ex is OperationCanceledException && ct.IsCancellationRequested)
                    {
                        throw;
                    }

                    errors++;
                    _logger.LogError(
                        ex,
                        "Chyba při zpracování balíčku {EntryName} (hash: {FileHash}).",
                        entry.Name,
                        fileHash ?? "neznámý");
                }

                ReportProgress(processed, totalEntries, imported, skipped, errors, sw);
            }

            sw.Stop();
            var elapsed = sw.Elapsed;
            var rate = processed / Math.Max(0.1, elapsed.TotalSeconds);
            _logger.LogInformation(
                "Import dokončen za {Elapsed}. Rychlost: {Rate:F1} balíčků/s. " +
                "Celkem balíčků: {TotalEntries}, importováno: {Imported}, přeskočeno: {Skipped} (hash už je v import_batches), chyb: {Errors}.",
                FormatElapsed(elapsed),
                rate,
                totalEntries,
                imported,
                skipped,
                errors);
            _logger.LogInformation(
                "Zastávky: {Stops:N0}, zastávky v trase: {RouteStops:N0}, spoje: {Trips:N0}, časy zastavení: {StopTimes:N0}.",
                totalStops,
                totalRouteStops,
                totalTrips,
                totalStopTimes);

            var result = new ImportSourceResult(Name, processed, imported, skipped, errors);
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
                    errors == 0 ? null : $"Chyby při zpracování {errors} balíčků.");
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

    private const string Name = "JDF";

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours} h {elapsed.Minutes} min {elapsed.Seconds} s"
            : $"{elapsed.Minutes} min {elapsed.Seconds} s";

    private static async Task<string> ComputeEntryHashAsync(ZipArchiveEntry entry, CancellationToken ct)
    {
        await using var entryStream = entry.Open();
        var hashBytes = await SHA256.HashDataAsync(entryStream, ct);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private void ReportProgress(
        int processed,
        int total,
        int imported,
        int skipped,
        int errors,
        Stopwatch sw)
    {
        if (processed % 250 == 0 || processed == total)
        {
            var rate = processed / Math.Max(0.1, sw.Elapsed.TotalSeconds);
            _logger.LogInformation(
                "[{Processed}/{Total}] ({Percentage} %) Importováno: {Imported}, Přeskočeno: {Skipped}, Chyb: {Errors} ({Rate:F0} balíčků/s)",
                processed,
                total,
                total == 0 ? 100 : (processed * 100) / total,
                imported,
                skipped,
                errors,
                rate);
        }
    }
}
