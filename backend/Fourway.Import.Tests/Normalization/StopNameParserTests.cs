using Fourway.Import.Normalization;
using Xunit;

namespace Fourway.Import.Tests.Normalization;

public sealed class StopNameParserTests
{
    [Theory]
    [InlineData("OD TESCO a ATRIUM", "Hradec Králové", null, "OD TESCO a ATRIUM")]
    [InlineData("Lipky", "Hradec Králové", null, "Lipky")]
    [InlineData("KUKLENY náměstí", "Hradec Králové", "Kukleny", "náměstí")]
    [InlineData("Třebeš", "Hradec Králové", "Třebeš", null)]
    [InlineData("Pouchov", "Hradec Králové", "Pouchov", null)]
    [InlineData("Svobodné Dvory", "Hradec Králové", "Svobodné Dvory", null)]
    [InlineData("Březhrad", "Hradec Králové", "Březhrad", null)]
    [InlineData("MALŠ. - U STŘELNICE", "Hradec Králové", "Malšovice", "U STŘELNICE")]
    [InlineData("MALŠOVICE U STŘELNICE", "Hradec Králové", "Malšovice", "U STŘELNICE")]
    [InlineData("SLEZSKÉ PŘ.- CIHELNA", "Hradec Králové", "Slezské Předměstí", "CIHELNA")]
    [InlineData("Fakultní nemocnice", "Hradec Králové", null, "Fakultní nem.")]
    [InlineData("Fakultní nem.", "Hradec Králové", null, "Fakultní nem.")]
    [InlineData("Buzulucká", "Hradec Králové", "Slezské Předměstí", "Buzulucká")]
    [InlineData("Vysoká nad Labem", "Vysoká nad Labem", null, null)]
    [InlineData("Lochenice kostel", "Lochenice", null, "kostel")]
    [InlineData("Křižovatka Běleč", "Běleč nad Orlicí", null, null)]
    public void ParseHradecKralove_ReturnsExpectedParts(
        string rawName,
        string expectedMunicipality,
        string? expectedPart,
        string? expectedDetail)
    {
        var parsed = StopNameParser.ParseHradecKralove(rawName);

        Assert.Equal(expectedMunicipality, parsed.Municipality);
        Assert.Equal(expectedPart, parsed.MunicipalityPart);
        Assert.Equal(expectedDetail, parsed.LocalityDetail);
    }

    [Fact]
    public void ParseHradecKralove_CollapsesWhitespace()
    {
        var parsed = StopNameParser.ParseHradecKralove("  OD   TESCO   a ATRIUM  ");

        Assert.Equal("Hradec Králové", parsed.Municipality);
        Assert.Null(parsed.MunicipalityPart);
        Assert.Equal("OD TESCO a ATRIUM", parsed.LocalityDetail);
    }

    [Fact]
    public void TryParseKnownPrefix_ReturnsFalseForUnknownCityStop()
    {
        Assert.False(StopNameParser.TryParseKnownPrefix("Lipky", out _));

        Assert.True(StopNameParser.TryParseKnownPrefix("Třebeš", out var parsed));
        Assert.Equal("Hradec Králové", parsed.Municipality);
        Assert.Equal("Třebeš", parsed.MunicipalityPart);
    }
}
