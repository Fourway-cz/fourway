using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Fourway.Core.Infrastructure.Email;
using MailKit.Security;
using Xunit;

namespace Fourway.Core.Tests.Authentication;

public sealed class AuthConfigurationTests
{
    [Fact]
    public void GoogleIsDisabledWhenBothValuesAreMissing()
    {
        var options = new GoogleAuthOptions();

        Assert.False(options.HasValues);
        Assert.False(options.IsConfigured);
        Assert.True(options.IsValid);
    }

    [Theory]
    [InlineData("client-id", "")]
    [InlineData("client-id", "   ")]
    [InlineData("", "client-secret")]
    [InlineData("   ", "client-secret")]
    public void GoogleIsInvalidWhenOnlyOneValueIsSet(string clientId, string clientSecret)
    {
        var options = new GoogleAuthOptions
        {
            ClientId = clientId,
            ClientSecret = clientSecret
        };

        Assert.True(options.HasValues);
        Assert.False(options.IsConfigured);
        Assert.False(options.IsValid);
    }

    [Fact]
    public void GoogleIsValidWhenBothValuesAreSet()
    {
        var options = new GoogleAuthOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret"
        };

        Assert.True(options.HasValues);
        Assert.True(options.IsConfigured);
        Assert.True(options.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/api")]
    [InlineData("/v1/")]
    public void SafeApiPrefixesAreAccepted(string prefix)
    {
        var options = new AuthOptions { PublicApiPrefix = prefix };

        Assert.True(options.HasValidPublicApiPrefix);
    }

    [Theory]
    [InlineData("api")]
    [InlineData("//evil.example")]
    [InlineData("/api?x=1")]
    [InlineData("/api#fragment")]
    [InlineData("/api\\evil")]
    [InlineData("/api\nSet-Cookie: x=y")]
    public void UnsafeApiPrefixesAreRejected(string prefix)
    {
        var options = new AuthOptions { PublicApiPrefix = prefix };

        Assert.False(options.HasValidPublicApiPrefix);
    }

    [Fact]
    public void BuildWebUrlNormalizesSlashes()
    {
        var options = new AuthOptions { PublicOrigin = "https://fourway.example/" };

        Assert.Equal("https://fourway.example/", options.BuildWebUrl("/"));
        Assert.Equal("https://fourway.example/search", options.BuildWebUrl("search"));
        Assert.Equal("https://fourway.example/search", options.BuildWebUrl("/search"));
    }

    [Theory]
    [InlineData("", "/api/v1/auth/google/complete")]
    [InlineData("/v1", "/v1/v1/auth/google/complete")]
    [InlineData("/transport/", "/transport/v1/auth/google/complete")]
    public void BuildPublicApiUrlUsesConfiguredPrefix(string prefix, string expectedPath)
    {
        var options = new AuthOptions
        {
            PublicOrigin = "https://fourway.example",
            PublicApiPrefix = prefix
        };

        Assert.Equal(
            $"https://fourway.example{expectedPath}",
            options.BuildPublicApiUrl("/v1/auth/google/complete"));
    }

    [Fact]
    public void BuildErrorUrlUsesConfiguredOriginAndEncodesCode()
    {
        var options = new AuthOptions { PublicOrigin = "https://fourway.example/" };

        Assert.Equal(
            "https://fourway.example/prihlaseni?error=invalid%20callback%26x",
            AuthWebPaths.BuildErrorUrl(options, "invalid callback&x"));
    }

    [Fact]
    public void ValidSmtpConfigurationPasses()
    {
        var options = new SmtpOptions
        {
            Host = "smtp.example.com",
            FromAddress = "dev@example.com",
            Username = "user",
            Password = "secret"
        };

        Assert.True(options.IsValid(isDevelopment: false));
    }

    [Fact]
    public void SmtpWithoutTlsIsAllowedOnlyInDevelopment()
    {
        var options = new SmtpOptions
        {
            Host = "smtp.example.com",
            FromAddress = "dev@example.com",
            Security = SecureSocketOptions.None
        };

        Assert.True(options.IsValid(isDevelopment: true));
        Assert.False(options.IsValid(isDevelopment: false));
    }

    [Theory]
    [InlineData(SecureSocketOptions.StartTls)]
    [InlineData(SecureSocketOptions.SslOnConnect)]
    public void SecureSmtpModesAreValidInProduction(SecureSocketOptions security)
    {
        var options = new SmtpOptions
        {
            Host = "smtp.example.com",
            FromAddress = "dev@example.com",
            Security = security
        };

        Assert.True(options.IsValid(isDevelopment: false));
    }

    [Fact]
    public void SmtpRejectsPartialOrInvalidSettings()
    {
        var valid = new SmtpOptions
        {
            Host = "smtp.example.com",
            FromAddress = "dev@example.com"
        };

        Assert.False(new SmtpOptions { Host = "", FromAddress = valid.FromAddress }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = "not-an-email" }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = valid.FromAddress, Port = 0 }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = valid.FromAddress, Port = 65536 }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = valid.FromAddress, Username = "user" }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = valid.FromAddress, Password = "secret" }.IsValid(true));
        Assert.False(new SmtpOptions { Host = valid.Host, FromAddress = valid.FromAddress, FromName = " " }.IsValid(true));
    }
}
