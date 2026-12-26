using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fourway.Core.Tests.Authentication;

public sealed class GoogleAuthenticationExtensionsTests
{
    [Fact]
    public void ConfiguredGoogleRegistersProfileScope()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            ["Auth:Google:ClientId"] = "client-id",
            ["Auth:Google:ClientSecret"] = "client-secret"
        });

        var options = provider
            .GetRequiredService<IOptionsMonitor<GoogleOptions>>()
            .Get(GoogleDefaults.AuthenticationScheme);

        Assert.Equal("client-id", options.ClientId);
        Assert.Equal("client-secret", options.ClientSecret);
        Assert.Contains("openid", options.Scope);
        Assert.Contains("email", options.Scope);
        Assert.Contains("profile", options.Scope);
    }

    [Fact]
    public async Task UnconfiguredGoogleDoesNotRegisterHandler()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>());

        var scheme = await provider
            .GetRequiredService<IAuthenticationSchemeProvider>()
            .GetSchemeAsync(GoogleDefaults.AuthenticationScheme);

        Assert.Null(scheme);
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services
            .AddAuthentication()
            .AddFourwayGoogle(
                configuration,
                new TestHostEnvironment(),
                new AuthOptions { PublicOrigin = "http://localhost:3000" });
        return services.BuildServiceProvider();
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Fourway.Core.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
