using Fourway.Core.Infrastructure.Authentication;
using Xunit;

namespace Fourway.Core.Tests.Authentication;

public sealed class ReturnUrlValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingValueFallsBackToRoot(string? value)
    {
        Assert.True(ReturnUrlValidation.TryNormalize(value, out var normalized));
        Assert.Equal("/", normalized);
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/search?from=Praha#results", "/search?from=Praha#results")]
    [InlineData("  /project/about  ", "/project/about")]
    public void LocalPathsAreAccepted(string value, string expected)
    {
        Assert.True(ReturnUrlValidation.TryNormalize(value, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("search")]
    [InlineData("/search\nSet-Cookie: x=y")]
    public void SuspiciousValuesAreRejected(string value)
    {
        Assert.False(ReturnUrlValidation.TryNormalize(value, out var normalized));
        Assert.Equal("/", normalized);
    }

    [Fact]
    public void TooLongValueIsRejected()
    {
        var value = "/" + new string('a', ReturnUrlValidation.MaxLength);

        Assert.False(ReturnUrlValidation.TryNormalize(value, out _));
    }
}
