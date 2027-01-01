using Fourway.Core.Features.Realtime;
using Fourway.Core.Infrastructure.Realtime;
using Xunit;

namespace Fourway.Core.Tests.Features.Realtime;

public sealed class RealtimeBoundingBoxTests
{
    [Fact]
    public void TryParseReadsPidBoundingBoxOrderAndAppliesTenPercentPadding()
    {
        Assert.True(RealtimeBoundingBox.TryParse(
            "50.2,14.2,50.0,14.4",
            out var bounds));

        var padded = bounds.WithPadding();

        Assert.Equal(50.22, padded.North, 6);
        Assert.Equal(14.18, padded.West, 6);
        Assert.Equal(49.98, padded.South, 6);
        Assert.Equal(14.42, padded.East, 6);
        Assert.True(padded.Contains(50.21, 14.19));
        Assert.False(padded.Contains(50.23, 14.19));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("50.1,14.1,50.2,14.2")]
    [InlineData("91,14,50,15")]
    [InlineData("50,181,49,15")]
    [InlineData("NaN,14,49,15")]
    [InlineData("50,15,49,14,0")]
    public void TryParseRejectsInvalidBoundingBoxes(string? value)
    {
        Assert.False(RealtimeBoundingBox.TryParse(value, out _));
    }

    [Fact]
    public void StreamRealtimeVehiclesValidatorAcceptsOnlyValidBoundingBoxes()
    {
        var validator = new StreamRealtimeVehiclesValidator();

        Assert.True(validator.Validate(new StreamRealtimeVehiclesRequest("50.2,14.2,50.0,14.4")).IsValid);
        Assert.False(validator.Validate(new StreamRealtimeVehiclesRequest(null)).IsValid);
        Assert.False(validator.Validate(new StreamRealtimeVehiclesRequest("50.2,14.2,50.0")).IsValid);
    }
}
