using Microsoft.Extensions.Logging;

namespace Fourway.Import.Sources.Common;

/// <summary>
/// Stahuje archivní soubor (ZIP) z HTTP(S) URL do dočasného souboru.
/// Sdílené pro všechny importní zdroje (JDF, GTFS, ...).
/// </summary>
public sealed class HttpArchiveDownloader
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpArchiveDownloader> _logger;

    public HttpArchiveDownloader(ILogger<HttpArchiveDownloader> logger, HttpClient? httpClient = null)
    {
        _logger = logger;
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(30)
        };
    }

    public async Task<string> DownloadAsync(string url, string destinationPath, CancellationToken ct = default)
    {
        _logger.LogInformation("Stahuji {Url}...", url);

        using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? -1L;
        await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
        await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long totalRead = 0;
        int read;
        var lastReported = 0;

        while ((read = await contentStream.ReadAsync(buffer, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            totalRead += read;

            if (totalBytes > 0)
            {
                var percentage = (int)((totalRead * 100) / totalBytes);
                if (percentage >= lastReported + 10)
                {
                    lastReported = percentage;
                    _logger.LogInformation(
                        "Staženo: {Percentage} % ({DownloadedMb} MB / {TotalMb} MB)",
                        percentage,
                        totalRead / (1024 * 1024),
                        totalBytes / (1024 * 1024));
                }
            }
        }

        _logger.LogInformation("Stažení dokončeno ({SizeMb} MB).", totalRead / (1024 * 1024));
        return destinationPath;
    }
}
