using Fourway.Import.Configuration;
using Fourway.Import.Persistence;
using Fourway.Import.Pipeline;
using Fourway.Import.Sources.Common;
using Fourway.Import.Sources.Gtfs;
using Fourway.Import.Sources.Jdf;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

var configuration = LoadAppSettings();

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.AddConfiguration(configuration.GetSection("Logging"));
    builder.AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
        options.UseUtcTimestamp = false;
    });
    builder.SetMinimumLevel(LogLevel.Information);
});

var logger = loggerFactory.CreateLogger("Fourway.Import");

var options = new ImportOptions();
string? connectionString = null;

for (var i = 0; i < args.Length; i++)
{
    var arg = args[i];
    if (arg.Equals("--file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        options.LocalZipPath = args[++i];
    }
    else if (arg.Equals("--url", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        options.JdfUrl = args[++i];
    }
    else if (arg.Equals("--sources", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        options.Sources = args[++i]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .ToArray();
    }
    else if (arg.Equals("--gtfs-file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        options.GtfsArchivePath = args[++i];
    }
    else if (arg.Equals("--gtfs-url", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        options.GtfsUrl = args[++i];
    }
    else if (arg.Equals("--connection-string", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        connectionString = args[++i];
    }
    else if (arg.Equals("--dry-run", StringComparison.OrdinalIgnoreCase))
    {
        options.DryRun = true;
    }
    else if (arg.Equals("--reset", StringComparison.OrdinalIgnoreCase))
    {
        options.ResetDatabase = true;
    }
    else if (arg.Equals("--help", StringComparison.OrdinalIgnoreCase) || arg.Equals("-h", StringComparison.OrdinalIgnoreCase))
    {
        PrintUsage();
        return 0;
    }
}

logger.LogInformation("=== Fourway.Import CLI ===");

connectionString ??= Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? Environment.GetEnvironmentVariable("DEFAULT_CONNECTION")
    ?? configuration.GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(connectionString) && !options.DryRun)
{
    logger.LogError(
        "Nebyl zadán žádný databázový connection string. " +
        "Nastavte proměnnou prostředí ConnectionStrings__DefaultConnection nebo předejte parametr --connection-string. " +
        "Pro testování bez DB můžete použít přepínač --dry-run.");
    return 1;
}

using var cancellationSource = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellationSource.Cancel();
};
Console.CancelKeyPress += cancelHandler;

try
{
    await using var bulkImporter = new PostgresBulkImporter(
        connectionString ?? "Host=localhost;Database=dummy",
        loggerFactory.CreateLogger<PostgresBulkImporter>(),
        new StopResolver(loggerFactory.CreateLogger<StopResolver>()));
    var sources = new List<IImportSource>();
    var httpDownloader = new HttpArchiveDownloader(loggerFactory.CreateLogger<HttpArchiveDownloader>());

    if (options.Sources.Contains("jdf"))
    {
        var jdfOrchestrator = new JdfImportOrchestrator(
            bulkImporter,
            options,
            loggerFactory.CreateLogger<JdfImportOrchestrator>());
        sources.Add(new JdfImportSource(
            options,
            httpDownloader,
            jdfOrchestrator,
            loggerFactory.CreateLogger<JdfImportSource>()));
    }

    if (options.Sources.Contains("gtfs"))
    {
        var gtfsOrchestrator = new GtfsImportOrchestrator(
            bulkImporter,
            options,
            loggerFactory.CreateLogger<GtfsImportOrchestrator>());
        sources.Add(new GtfsImportSource(
            options,
            httpDownloader,
            gtfsOrchestrator,
            loggerFactory.CreateLogger<GtfsImportSource>()));
    }

    if (sources.Count == 0)
    {
        logger.LogError("Nebyly vybrány žádné zdroje (--sources jdf,gtfs).");
        return 1;
    }

    var coordinator = new ImportCoordinator(
        sources,
        bulkImporter,
        options,
        loggerFactory.CreateLogger<ImportCoordinator>());

    return await coordinator.RunAsync(cancellationSource.Token) ? 0 : 1;
}
catch (OperationCanceledException) when (cancellationSource.IsCancellationRequested)
{
    logger.LogWarning("Import byl přerušen.");
    return 130;
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Import selhal: {ErrorMessage}", ex.Message);
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}

static IConfiguration LoadAppSettings()
{
    var builder = new ConfigurationBuilder();
    foreach (var directory in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        builder.AddJsonFile(Path.Combine(directory, "appsettings.json"), optional: true);
    }

    // Allows overriding any setting (including Logging:LogLevel) from the environment,
    // e.g. Logging__LogLevel__Fourway.Import=Debug.
    builder.AddEnvironmentVariables();

    return builder.Build();
}

static void PrintUsage()
{
    Console.WriteLine("""
        Použití: Fourway.Import [přepínače]

        Přepínače:
          --file <cesta>               Cesta k lokálnímu JDF.zip (přeskočí stahování ze sítě)
          --url <adresa>               Vlastní URL pro stažení JDF.zip
          --sources <seznam>           Zdroj(e) k importu: jdf, gtfs (výchozí: jdf,gtfs)
          --gtfs-file <cesta>          Cesta k lokálnímu GTFS zip archivu (přeskočí stahování)
          --gtfs-url <adresa>          Vlastní URL pro stažení GTFS zip archivu
          --connection-string <conn>   Connection string k PostgreSQL
          --dry-run                    Pouze parsování a hashování, nezapisuje do databáze
          --reset                      Před importem vyprázdní databázi (TRUNCATE všech tabulek)
          --help, -h                   Zobrazí tuto nápovědu

        Proměnné prostředí:
          ConnectionStrings__DefaultConnection   Výchozí connection string
          Logging__LogLevel__Fourway.Import      Úroveň logování (např. Debug)
        """);
}
