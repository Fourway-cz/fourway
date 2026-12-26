using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Infrastructure.Authentication;

public sealed class ApiKeyMiddleware
{
    public const string HeaderName = "X-Api-Key";

    private readonly RequestDelegate _next;
    private readonly ILogger<ApiKeyMiddleware> _logger;
    private readonly byte[] _expectedKeyHash;

    public ApiKeyMiddleware(
        RequestDelegate next,
        IOptions<ApiKeyOptions> options,
        ILogger<ApiKeyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _expectedKeyHash = HashKey(options.Value.Value);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!RequiresApiKey(context.Request.Path))
        {
            await _next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue(HeaderName, out var values)
            || values.Count != 1
            || !IsValid(values[0]))
        {
            _logger.LogWarning(
                "Rejected API request with a missing or invalid API key. Method: {Method}, Path: {Path}",
                context.Request.Method,
                context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsJsonAsync(
                new ErrorResponse("Neplatný nebo chybějící API klíč."));
            return;
        }

        await _next(context);
    }

    private bool IsValid(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        var candidateHash = HashKey(candidate);
        return CryptographicOperations.FixedTimeEquals(candidateHash, _expectedKeyHash);
    }

    private static byte[] HashKey(string key) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(key));

    private static bool RequiresApiKey(PathString path) =>
        path.StartsWithSegments("/v1") || path.StartsWithSegments("/swagger");
}

public static class ApiKeyExtensions
{
    public static IServiceCollection AddApiKeyProtection(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<ApiKeyOptions>()
            .Bind(configuration.GetSection(ApiKeyOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Value)
                    && options.Value.Length >= ApiKeyOptions.MinimumLength,
                $"ApiKey:Value must be set and at least {ApiKeyOptions.MinimumLength} characters long.")
            .ValidateOnStart();

        return services;
    }

    public static IApplicationBuilder UseApiKeyProtection(this IApplicationBuilder app)
    {
        return app.UseMiddleware<ApiKeyMiddleware>();
    }
}
