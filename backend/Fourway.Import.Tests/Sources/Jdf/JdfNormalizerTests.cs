using Fourway.Import.Sources.Jdf.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;
using Xunit;

namespace Fourway.Import.Tests.Sources.Jdf;

public sealed class JdfNormalizerTests
{
    private static readonly DateOnly ValidFrom = new(2026, 1, 1);
    private static readonly DateOnly ValidTo = new(2026, 12, 31);

    [Fact]
    public void ResolvePublicNumber_PrefersLinExt()
    {
        var package = CreatePackage(
            linExt: new RawLinExt("615009", 1, "30029", "1", true, 0));

        var publicNumber = JdfNormalizer.ResolvePublicNumber(package, package.Linky[0]);

        Assert.Equal("1", publicNumber);
    }

    [Theory]
    [InlineData("MHD HRADEC KRÁLOVÉ linka: 9    Hradec Králové,,ČKD Plotiště", "9")]
    [InlineData("MHD HRADEC KRÁLOVÉ linka: 5Š   Hradec Králové,,Terminál HD", "5Š")]
    [InlineData("MHD HRADEC KRÁLOVÉ linka: 27R  Hradec Králové,,Terminál HD", "27R")]
    [InlineData("MHD HRADEC KRÁLOVÉ vánoční trhy", "VL")]
    public void ResolvePublicNumber_FallsBackToRouteName(string routeName, string expected)
    {
        var package = CreatePackage(routeName: routeName);

        var publicNumber = JdfNormalizer.ResolvePublicNumber(package, package.Linky[0]);

        Assert.Equal(expected, publicNumber);
    }

    [Fact]
    public void ResolvePublicNumber_ReturnsNullForNonDpmhkRouteWithoutLinExt()
    {
        var package = CreatePackage(
            ico: "12345678",
            routeName: "Regionální linka linka: 9");

        var publicNumber = JdfNormalizer.ResolvePublicNumber(package, package.Linky[0]);

        Assert.Null(publicNumber);
    }

    [Fact]
    public void IsHradecKralovePackage_DetectsDpmhkByIco()
    {
        var package = CreatePackage();

        Assert.True(JdfNormalizer.IsHradecKralovePackage(package));
    }

    [Fact]
    public void IsHradecKralovePackage_IgnoresRoutesThatOnlyMentionHradec()
    {
        var package = CreatePackage(
            ico: "12345678",
            routeName: "Hradec Králové - Praha");

        Assert.False(JdfNormalizer.IsHradecKralovePackage(package));
    }

    private static JdfPackage CreatePackage(
        string? ico = JdfNormalizer.DpmhkIco,
        string routeName = "MHD HRADEC KRÁLOVÉ linka: 9    Hradec Králové,,Terminál HD",
        params RawLinExt[] linExt)
    {
        var package = new JdfPackage
        {
            ArchiveName = "test.zip",
            FileHash = "test-hash"
        };

        package.Linky.Add(new RawLinka(
            CisloLinky: "615009",
            NazevLinky: routeName,
            IcDopravce: ico,
            TypLinky: "A",
            DopravniProstredek: "A",
            JednosmernyProvoz: false,
            PlatnostLicenceOd: null,
            PlatnostLicenceDo: null,
            CisloLicence: null,
            SchvalujiciOrgan: null,
            PlatnostOd: ValidFrom,
            PlatnostDo: ValidTo,
            CisloDopravce: 1,
            RozliseniLinky: 0));

        package.Dopravci.Add(new RawDopravce(
            IcDopravce: ico,
            DicDopravce: null,
            NazevDopravce: "Dopravní podnik města Hradce Králové, a.s.",
            DruhDopravce: 1,
            JmenoFyzickeOsoby: null,
            SidloProvozovna: null,
            TelefonPredvolba: null,
            Telefon1: null,
            Telefon2: null,
            Fax: null,
            Email: null,
            Web: null,
            CisloDopravce: 1));

        package.LinExt.AddRange(linExt);

        return package;
    }
}
