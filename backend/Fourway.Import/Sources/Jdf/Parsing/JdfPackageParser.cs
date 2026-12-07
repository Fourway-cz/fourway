using System.IO.Compression;
using Fourway.Import.Sources.Jdf.Parsing.Csv;

namespace Fourway.Import.Sources.Jdf.Parsing;

public sealed class JdfPackage
{
    public required string ArchiveName { get; init; }
    public required string FileHash { get; init; }
    public RawVerzeJdf? Verze { get; set; }
    public List<RawDopravce> Dopravci { get; } = [];
    public List<RawLinka> Linky { get; } = [];
    public List<RawZastavka> Zastavky { get; } = [];
    public List<RawZaslinka> Zaslinky { get; } = [];
    public List<RawSpoj> Spoje { get; } = [];
    public List<RawZasspoj> Zasspoje { get; } = [];
    public List<RawCaskod> Caskody { get; } = [];
    public List<RawLinExt> LinExt { get; } = [];
    public List<RawAltDop> AltDop { get; } = [];
}

/// <summary>
/// Rozložení polí v souborech JDF dávky. Starší formáty měly menší počet
/// sloupců a některá pole na pozicích, které v novějších verzích obsazují
/// jiné údaje.
/// </summary>
internal enum JdfLayout
{
    /// <summary>JDF 1.8 a 1.9 — minimum polí, bez Rozlišení linky/dopravce.</summary>
    Legacy,

    /// <summary>JDF 1.10 — bez Jednosměrného JŘ, Zasspoje má 12 polí.</summary>
    V110,

    /// <summary>JDF 1.11 a novější — plný layout.</summary>
    V111
}

public static class JdfPackageParser
{
    public static JdfPackage Parse(ZipArchive archive, string archiveName, string fileHash)
    {
        var package = new JdfPackage
        {
            ArchiveName = archiveName,
            FileHash = fileHash
        };

        // VerzeJDF načítáme před ostatními soubory — podle ní se liší
        // počet a význam polí ve všech ostatních souborech.
        var layout = JdfLayout.V111;
        foreach (var entry in archive.Entries)
        {
            if (!Path.GetFileName(entry.FullName).Equals("VerzeJDF.txt", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using (var stream = entry.Open())
            {
                package.Verze = ParseVerze(stream);
            }

            layout = DetectLayout(package.Verze?.CisloVerze);
            break;
        }

        foreach (var entry in archive.Entries)
        {
            var fileName = Path.GetFileName(entry.FullName);
            if (string.IsNullOrEmpty(fileName) ||
                fileName.Equals("VerzeJDF.txt", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var stream = entry.Open();

            if (fileName.Equals("Dopravci.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Dopravci.AddRange(ParseDopravci(stream, layout));
            }
            else if (fileName.Equals("Linky.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Linky.AddRange(ParseLinky(stream, layout));
            }
            else if (fileName.Equals("Zastavky.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Zastavky.AddRange(ParseZastavky(stream));
            }
            else if (fileName.Equals("Zaslinky.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Zaslinky.AddRange(ParseZaslinky(stream, layout));
            }
            else if (fileName.Equals("Spoje.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Spoje.AddRange(ParseSpoje(stream, layout));
            }
            else if (fileName.Equals("Zasspoje.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Zasspoje.AddRange(ParseZasspoje(stream, layout));
            }
            else if (fileName.Equals("Caskody.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.Caskody.AddRange(ParseCaskody(stream, layout));
            }
            else if (fileName.Equals("LinExt.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.LinExt.AddRange(ParseLinExt(stream));
            }
            else if (fileName.Equals("Altdop.txt", StringComparison.OrdinalIgnoreCase))
            {
                package.AltDop.AddRange(ParseAltDop(stream));
            }
        }

        if (package.Linky.Count != 1)
        {
            throw new InvalidDataException(
                $"Balíček '{archiveName}' (JDF {package.Verze?.CisloVerze ?? "neznámá"}) obsahuje {package.Linky.Count} platných linek; očekávána je právě jedna.");
        }

        return package;
    }

    private static JdfLayout DetectLayout(string? version)
    {
        if (Version.TryParse(version, out var parsed) && parsed.Major == 1)
        {
            if (parsed.Minor < 10)
            {
                return JdfLayout.Legacy;
            }

            if (parsed.Minor == 10)
            {
                return JdfLayout.V110;
            }
        }

        // Neznámá nebo novější verze — předpokládáme nejnovější známý layout.
        return JdfLayout.V111;
    }

    private static RawVerzeJdf? ParseVerze(Stream stream)
    {
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            // Starší JDF (1.8/1.9) měly VerzeJDF.txt jen s jediným polem —
            // číslem verze; zbylé atributy bereme jako prázdné.
            if (record.Count < 1)
            {
                continue;
            }

            return new RawVerzeJdf(
                CisloVerze: record[0],
                IdentifikaceDavky: record.Count > 1 ? NullIfEmpty(record[1]) : null,
                PopisDavky: record.Count > 2 ? NullIfEmpty(record[2]) : null,
                OznaceniZpracovatele: record.Count > 3 ? NullIfEmpty(record[3]) : null,
                DatumExportu: record.Count > 4 ? ParseDate(record[4]) : null);
        }

        return null;
    }

    private static IEnumerable<RawDopravce> ParseDopravci(Stream stream, JdfLayout layout)
    {
        // JDF 1.10+ má na konci pole Rozlišení dopravce; starší verze ne.
        var minFields = layout == JdfLayout.Legacy ? 12 : 13;
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < minFields) continue;

            yield return new RawDopravce(
                IcDopravce: NullIfEmpty(record[0]),
                DicDopravce: NullIfEmpty(record[1]),
                NazevDopravce: record[2],
                DruhDopravce: int.TryParse(record[3], out var d) ? d : 1,
                JmenoFyzickeOsoby: NullIfEmpty(record[4]),
                SidloProvozovna: NullIfEmpty(record[5]),
                TelefonPredvolba: NullIfEmpty(record[6]),
                Telefon1: NullIfEmpty(record[7]),
                Telefon2: NullIfEmpty(record[8]),
                Fax: NullIfEmpty(record[9]),
                Email: NullIfEmpty(record[10]),
                Web: NullIfEmpty(record[11]),
                CisloDopravce: record.Count > 12 && int.TryParse(record[12], out var cd) ? cd : 1);
        }
    }

    private static IEnumerable<RawLinka> ParseLinky(Stream stream, JdfLayout layout)
    {
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            var validFrom = layout switch
            {
                // JDF 1.8/1.9: [0]číslo [1]název [2]IČ [3]typ [4]rezerva
                //   [5]číslo licence [6]lic. od [7]lic. do [8]JŘ od [9]JŘ do
                JdfLayout.Legacy when record.Count >= 10 => ParseDate(record[8]),
                // JDF 1.10: bez Jednosměrného JŘ — JŘ od je na idx 12
                JdfLayout.V110 when record.Count >= 16 => ParseDate(record[12]),
                // JDF 1.11+: JŘ od je na idx 13
                _ when record.Count >= 17 => ParseDate(record[13]),
                _ => null
            };

            if (validFrom is null) continue;

            yield return layout switch
            {
                JdfLayout.Legacy => new RawLinka(
                    CisloLinky: record[0],
                    NazevLinky: record[1],
                    IcDopravce: NullIfEmpty(record[2]),
                    TypLinky: record[3],
                    DopravniProstredek: "",
                    JednosmernyProvoz: false,
                    PlatnostLicenceOd: ParseDate(record[6]),
                    PlatnostLicenceDo: ParseDate(record[7]),
                    CisloLicence: NullIfEmpty(record[5]),
                    SchvalujiciOrgan: null,
                    PlatnostOd: validFrom.Value,
                    PlatnostDo: ParseDate(record[9]),
                    CisloDopravce: 1,
                    RozliseniLinky: 1),
                JdfLayout.V110 => new RawLinka(
                    CisloLinky: record[0],
                    NazevLinky: record[1],
                    IcDopravce: NullIfEmpty(record[2]),
                    TypLinky: record[3],
                    DopravniProstredek: record[4],
                    JednosmernyProvoz: false,
                    PlatnostLicenceOd: ParseDate(record[10]),
                    PlatnostLicenceDo: ParseDate(record[11]),
                    CisloLicence: NullIfEmpty(record[9]),
                    SchvalujiciOrgan: null,
                    PlatnostOd: validFrom.Value,
                    PlatnostDo: ParseDate(record[13]),
                    CisloDopravce: int.TryParse(record[14], out var cd110) ? cd110 : 1,
                    RozliseniLinky: short.TryParse(record[15], out var rl110) ? rl110 : (short)1),
                _ => new RawLinka(
                    CisloLinky: record[0],
                    NazevLinky: record[1],
                    IcDopravce: NullIfEmpty(record[2]),
                    TypLinky: record[3],
                    DopravniProstredek: record[4],
                    JednosmernyProvoz: record[8] == "1",
                    PlatnostLicenceOd: ParseDate(record[11]),
                    PlatnostLicenceDo: ParseDate(record[12]),
                    CisloLicence: NullIfEmpty(record[10]),
                    SchvalujiciOrgan: null,
                    PlatnostOd: validFrom.Value,
                    PlatnostDo: ParseDate(record[14]),
                    CisloDopravce: int.TryParse(record[15], out var cd) ? cd : 1,
                    RozliseniLinky: short.TryParse(record[16], out var rl) ? rl : (short)1)
            };
        }
    }

    private static IEnumerable<RawZastavka> ParseZastavky(Stream stream)
    {
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < 6 || !int.TryParse(record[0], out var id)) continue;

            var pevneKody = new List<int>();
            // Pevné kódy jsou na pozicích 6–11 (šest polí ve všech verzích JDF).
            for (var i = 6; i < Math.Min(12, record.Count); i++)
            {
                if (int.TryParse(record[i], out var pk) && pk > 0)
                {
                    pevneKody.Add(pk);
                }
            }

            yield return new RawZastavka(
                CisloZastavky: id,
                NazevObce: record[1],
                CastObce: NullIfEmpty(record[2]),
                BlizsiUrceni: NullIfEmpty(record[3]),
                Okres: record[4],
                Stat: record[5],
                PevneKody: pevneKody);
        }
    }

    private static IEnumerable<RawZaslinka> ParseZaslinky(Stream stream, JdfLayout layout)
    {
        // JDF 1.8/1.9: [0]linky [1]tarifní [2]rezerva [3]zastávka [4-6]pevné kódy
        // JDF 1.10+: [0]linky [1]tarifní [2]tarifní pásmo [3]zastávka
        //   [4]prům. doba [5-7]pevné kódy [8]rozlišení linky
        var minFields = layout == JdfLayout.Legacy ? 7 : 9;
        var pevneStart = layout == JdfLayout.Legacy ? 4 : 5;
        var pevneEnd = pevneStart + 3;
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < minFields ||
                !int.TryParse(record[1], out var seq) ||
                !int.TryParse(record[3], out var stopNo))
            {
                continue;
            }

            var pevneKody = new List<int>();
            for (var i = pevneStart; i < Math.Min(pevneEnd, record.Count); i++)
            {
                if (int.TryParse(record[i], out var pk) && pk > 0)
                {
                    pevneKody.Add(pk);
                }
            }

            yield return new RawZaslinka(
                CisloLinky: record[0],
                TarifniCislo: seq,
                // V legacy layoutu je idx 2 pole Rezerva, ne tarifní pásmo.
                TarifniPasmo: layout == JdfLayout.Legacy ? null : NullIfEmpty(record[2]),
                CisloZastavky: stopNo,
                PevneKody: pevneKody,
                RozliseniLinky: layout != JdfLayout.Legacy &&
                    short.TryParse(record[8], out var rl) ? rl : (short)1);
        }
    }

    private static IEnumerable<RawSpoj> ParseSpoje(Stream stream, JdfLayout layout)
    {
        // Všechny verze: [0]linky [1]spoj [2-11]pevné kódy.
        // JDF 1.10+: [12]kód skupiny [13]rozlišení linky; starší verze pole nemají.
        var minFields = layout == JdfLayout.Legacy ? 12 : 14;
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < minFields || !int.TryParse(record[1], out var tripNo))
            {
                continue;
            }

            var pevneKody = new List<int>();
            for (var i = 2; i < Math.Min(12, record.Count); i++)
            {
                if (int.TryParse(record[i], out var pk) && pk > 0)
                {
                    pevneKody.Add(pk);
                }
            }

            yield return new RawSpoj(
                CisloLinky: record[0],
                CisloSpoje: tripNo,
                PevneKody: pevneKody,
                RozliseniLinky: layout != JdfLayout.Legacy &&
                    short.TryParse(record[13], out var rl) ? rl : (short)1);
        }
    }

    private static IEnumerable<RawZasspoj> ParseZasspoje(Stream stream, JdfLayout layout)
    {
        // Layout polí se mezi verzemi JDF liší:
        //   Legacy (1.8/1.9, 10 polí): [4]stanoviště [5-6]pevné [7]km [8]příjezd [9]odjezd
        //   1.10 (12 polí):            [4]kód označníku [5]stanoviště [6-7]pevné [8]km
        //                             [9]příjezd [10]odjezd [11]rozlišení
        //   1.11+ (15 polí):          [4]kód označníku [5]stanoviště [6-8]pevné [9]km
        //                             [10]příjezd [11]odjezd [12]příjezd min. [13]odjezd max. [14]rozlišení
        var minFields = layout switch
        {
            JdfLayout.Legacy => 10,
            JdfLayout.V110 => 12,
            _ => 15
        };

        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < minFields ||
                !int.TryParse(record[1], out var tripNo) ||
                !int.TryParse(record[2], out var tarifNo) ||
                !int.TryParse(record[3], out var stopNo))
            {
                continue;
            }

            var (stanovisteIdx, pevneStart, pevneCount, kmIdx, prijIdx, odjIdx, maxIdx, rozlIdx) = layout switch
            {
                JdfLayout.Legacy => (4, 5, 2, 7, 8, 9, -1, -1),
                JdfLayout.V110 => (5, 6, 2, 8, 9, 10, -1, 11),
                _ => (5, 6, 3, 9, 10, 11, 12, 14)
            };

            var pevneKody = new List<int>();
            for (var i = pevneStart; i < pevneStart + pevneCount && i < record.Count; i++)
            {
                if (int.TryParse(record[i], out var pk) && pk > 0)
                {
                    pevneKody.Add(pk);
                }
            }

            int? km = kmIdx >= 0 && int.TryParse(record[kmIdx], out var parsedKm) ? parsedKm : null;

            yield return new RawZasspoj(
                CisloLinky: record[0],
                CisloSpoje: tripNo,
                TarifniCislo: tarifNo,
                CisloZastavky: stopNo,
                CisloStanoviste: NullIfEmpty(record[stanovisteIdx]),
                PevneKody: pevneKody,
                TarifniKm: null,
                SkutecneKm: km,
                CasPrijezduMinRaw: record[prijIdx],
                CasOdjezduMinRaw: record[odjIdx],
                CasPrijezduMaxRaw: maxIdx >= 0 ? record[maxIdx] : "",
                CasOdjezduMaxRaw: maxIdx >= 0 ? record[maxIdx + 1] : "",
                RozliseniLinky: rozlIdx >= 0 &&
                    short.TryParse(record[rozlIdx], out var rl) ? rl : (short)1);
        }
    }

    private static IEnumerable<RawCaskod> ParseCaskody(Stream stream, JdfLayout layout)
    {
        // Layout je ve všech verzích stejný; JDF 1.10+ má na konci Rozlišení linky.
        var minFields = layout == JdfLayout.Legacy ? 8 : 9;
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < minFields ||
                !int.TryParse(record[1], out var tripNo) ||
                !int.TryParse(record[2], out var idx) ||
                !int.TryParse(record[4], out var type))
            {
                continue;
            }

            yield return new RawCaskod(
                CisloLinky: record[0],
                CisloSpoje: tripNo,
                IndexCaskodu: idx,
                OznaceniCaskodu: NullIfEmpty(record[3]),
                TypCaskodu: type,
                DatumOd: ParseDate(record[5]),
                DatumDo: ParseDate(record[6]),
                TextPoznamky: NullIfEmpty(record[7]),
                RozliseniLinky: layout != JdfLayout.Legacy &&
                    short.TryParse(record[8], out var rl) ? rl : (short)1);
        }
    }

    private static IEnumerable<RawLinExt> ParseLinExt(Stream stream)
    {
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < 7 || !int.TryParse(record[1], out var seq))
            {
                continue;
            }

            yield return new RawLinExt(
                CisloLinky: record[0],
                PoradoveCislo: seq,
                KodDopravy: record[2],
                OznaceniLinky: record[3],
                PriznakIntegrace: record[4] == "1",
                RozliseniLinky: short.TryParse(record[6], out var rl) ? rl : (short)1);
        }
    }

    private static IEnumerable<RawAltDop> ParseAltDop(Stream stream)
    {
        foreach (var record in JdfCsvReader.ReadRecords(stream))
        {
            if (record.Count < 15 || !int.TryParse(record[1], out var tripNo))
            {
                continue;
            }

            yield return new RawAltDop(
                CisloLinky: record[0],
                CisloSpoje: tripNo,
                IcDopravce: NullIfEmpty(record[2]),
                PlatnostOd: ParseDate(record[11]),
                PlatnostDo: ParseDate(record[12]),
                CisloDopravce: int.TryParse(record[13], out var cd) ? cd : 1,
                RozliseniLinky: short.TryParse(record[14], out var rl) ? rl : (short)1);
        }
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    public static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length != 8)
        {
            return null;
        }

        if (int.TryParse(value.AsSpan(0, 2), out var day) &&
            int.TryParse(value.AsSpan(2, 2), out var month) &&
            int.TryParse(value.AsSpan(4, 4), out var year) &&
            day >= 1 && day <= 31 && month >= 1 && month <= 12 && year >= 1990 && year <= 2100)
        {
            try
            {
                return new DateOnly(year, month, day);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }
}
