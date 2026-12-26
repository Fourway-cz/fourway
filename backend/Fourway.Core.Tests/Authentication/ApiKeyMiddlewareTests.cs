using Fourway.Core.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fourway.Core.Tests.Authentication;

public sealed class ApiKeyMiddlewareTests
{
    private const string Key = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData("/v1")]
    [InlineData("/v1/stops")]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    public async Task ProtectedPathsRequireApiKey(string path)
    {
        var result = await InvokeAsync(path);

        Assert.False(result.NextCalled);
        Assert.Equal(StatusCodes.Status401Unauthorized, result.Context.Response.StatusCode);
        Assert.Equal("no-store", result.Context.Response.Headers.CacheControl.ToString());
        Assert.Contains("API klíč", await ReadBodyAsync(result.Context));
    }

    [Fact]
    public async Task InvalidOrDuplicateKeyIsRejected()
    {
        var wrong = await InvokeAsync("/v1/stops", Key + "x");
        var duplicate = await InvokeAsync(
            "/v1/stops",
            configure: context => context.Request.Headers[ApiKeyMiddleware.HeaderName] = new[] { Key, Key });

        Assert.Equal(StatusCodes.Status401Unauthorized, wrong.Context.Response.StatusCode);
        Assert.False(wrong.NextCalled);
        Assert.Equal(StatusCodes.Status401Unauthorized, duplicate.Context.Response.StatusCode);
        Assert.False(duplicate.NextCalled);
    }

    [Fact]
    public async Task ValidKeyPassesToNextMiddleware()
    {
        var result = await InvokeAsync("/v1/stops", Key);

        Assert.True(result.NextCalled);
        Assert.Equal(StatusCodes.Status200OK, result.Context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/health")]
    [InlineData("/v1evil")]
    public async Task UnprotectedPathsDoNotRequireApiKey(string path)
    {
        var result = await InvokeAsync(path);

        Assert.True(result.NextCalled);
    }

    private static async Task<(bool NextCalled, DefaultHttpContext Context)> InvokeAsync(
        string path,
        string? key = null,
        Action<HttpContext>? configure = null)
    {
        var nextCalled = false;
        var middleware = new ApiKeyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new ApiKeyOptions { Value = Key }),
            NullLogger<ApiKeyMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        if (key is not null)
        {
            context.Request.Headers[ApiKeyMiddleware.HeaderName] = key;
        }

        configure?.Invoke(context);
        await middleware.InvokeAsync(context);

        return (nextCalled, context);
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync();
    }
}
