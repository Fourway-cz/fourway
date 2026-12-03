using System.Text.RegularExpressions;
using Fourway.Core.Models;
using Fourway.Import.Parsing.Models;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Fourway.Import.Storage;

/// <summary>
/// Řeší identitu zastávky: normalizuje vstupní data ze zdroje a pokouší se
/// napárovat na existující řádek v <c>stops</c>, než se vytvoří nový.
/// </summary>
/// <remarks>
/// Deduplikační cascade (od nejpřísnějšího ke nejbenevolentnějšímu):
/// <list type="number">
/// <item>strict klíč (municipality, part, detail, district, country),</item>
/// <item>benevolentní <c>district_code</c> — <c>--</c> (neznámý okres) je wildcard
/// a naopak se doplňuje, když ho nová zastávka zná,</item>
/// <item>neuspořádaná dvojice <c>municipality_part</c> / <c>locality_detail</c> —
/// zdroje si občas prohodí, do kterého pole kvalifikátor patří,</item>
/// <item>nic nenašlo → insert s <c>ON CONFLICT</c> jako pojistka.</item>
/// </list>
/// Při nejednoznačné shodě (např. stejné jméno ve více různých okresech) se
/// zastávka raději vloží nová, než aby se riskovalo chybné spojení.
/// </remarks>
public sealed class StopResolver
{
    private readonly ILogger<StopResolver> _logger;

    /// <summary>
    /// Okrsek zapsaný za názvem obce, např. "Hradec Králové [HK]".
    /// </summary>
    private static readonly Regex DistrictSuffixRegex = new(
        @"\s*\[\s*([A-Za-z0-9]{2})\s*\]\s*$",
        RegexOptions.Compiled);

    public StopResolver(ILogger<StopResolver> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Najde nebo vytvoří zastávku pro surový JDF záznam a vrátí její id.
    /// Musí běžet uvnitř otevřené transakce.
    /// </summary>
    public async Task<Guid> ResolveAsync(
        RawZastavka raw,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        var municipality = NormalizeMunicipality(raw.NazevObce, out var districtFromName);

        var district = DeriveDistrict(raw.Okres);
        if (district == "--" && districtFromName is not null)
        {
            district = districtFromName;
        }

        var country = NormalizeCountryCode(raw.Stat);

        var hasPlatform = raw.PevneKody.Contains(15);
        var wheelchair = raw.PevneKody.Contains((int)FixedCode.WheelchairAccessible);
        var hasShelter = raw.PevneKody.Contains(16);
        var hasInfoBoard = raw.PevneKody.Contains(17);
        var hasLighting = raw.PevneKody.Contains(19);

        var stop = new Stop(
            municipality: municipality,
            municipalityPart: raw.CastObce,
            localityDetail: raw.BlizsiUrceni,
            districtCode: district,
            countryCode: country,
            location: null,
            locationSource: null,
            hasPlatform: hasPlatform,
            wheelchairAccessible: wheelchair,
            hasShelter: hasShelter,
            hasInfoBoard: hasInfoBoard,
            hasLighting: hasLighting);

        var flexibleMatchId = await TryResolveExistingAsync(
            stop.Municipality, stop.MunicipalityPart, stop.LocalityDetail,
            stop.DistrictCode, stop.CountryCode, conn, tx, ct);
        if (flexibleMatchId.HasValue)
        {
            return flexibleMatchId.Value;
        }

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO stops (
                id, municipality, municipality_part, locality_detail, district_code, country_code,
                location, location_source, has_platform, wheelchair_accessible, has_shelter,
                has_info_board, has_lighting
            )
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13)
            ON CONFLICT (municipality_normalized, municipality_part_normalized, locality_detail_normalized, district_code, country_code)
            DO UPDATE SET district_code = EXCLUDED.district_code
            RETURNING id, municipality_normalized, municipality_part_normalized, locality_detail_normalized, district_code, country_code;
            """, conn, tx);

        cmd.Parameters.AddWithValue(stop.Id);
        cmd.Parameters.AddWithValue(stop.Municipality);
        cmd.Parameters.AddWithValue((object?)stop.MunicipalityPart ?? DBNull.Value);
        cmd.Parameters.AddWithValue((object?)stop.LocalityDetail ?? DBNull.Value);
        cmd.Parameters.AddWithValue(stop.DistrictCode);
        cmd.Parameters.AddWithValue(stop.CountryCode);
        cmd.Parameters.AddWithValue(DBNull.Value);
        cmd.Parameters.AddWithValue(DBNull.Value);
        cmd.Parameters.AddWithValue(stop.HasPlatform);
        cmd.Parameters.AddWithValue(stop.WheelchairAccessible);
        cmd.Parameters.AddWithValue(stop.HasShelter);
        cmd.Parameters.AddWithValue(stop.HasInfoBoard);
        cmd.Parameters.AddWithValue(stop.HasLighting);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return reader.GetGuid(0);
        }

        return stop.Id;
    }

    /// <summary>
    /// Odstraní z názvu obce trailing suffix s kódem ("[HK]") a vrátí vyčištěný
    /// název. Kód je vypsán do <paramref name="districtFromName"/>.
    /// </summary>
    private static string NormalizeMunicipality(string municipality, out string? districtFromName)
    {
        districtFromName = null;
        var trimmed = municipality.Trim();
        var match = DistrictSuffixRegex.Match(trimmed);
        if (match.Success)
        {
            districtFromName = match.Groups[1].Value.ToUpperInvariant();
            trimmed = trimmed[..match.Index].TrimEnd();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? municipality : trimmed;
    }

    private static string DeriveDistrict(string? okres)
    {
        var district = (okres?.Length > 2 ? okres[..2] : okres)?.Trim().ToUpperInvariant();
        return string.IsNullOrWhiteSpace(district) ? "--" : district;
    }

    /// <summary>
    /// Zkusí najít existující zastávku, která se shoduje ve všech deduplicačních
    /// polích, kde <c>district_code</c> je benevolentní (<c>--</c> = neznámý
    /// okres) a kde <c>municipality_part</c> / <c>locality_detail</c> se berou
    /// jako neuspořádaná dvojice — zdroje si občas prohodí, do kterého pole
    /// kvalifikátor patří.
    /// </summary>
    /// <returns>
    /// Id existující zastávky, pokud je shoda jednoznačná. Pokud je v databázi
    /// zastávka bez okresu a nová zastávka okres má, doplní se okres u existujícího
    /// řádku. Při nejednoznačné shodě (více různých okresů) vrátí
    /// <see langword="null"/> a zastávka se vloží jako nová.
    /// </returns>
    private async Task<Guid?> TryResolveExistingAsync(
        string municipality,
        string? municipalityPart,
        string? localityDetail,
        string districtCode,
        string countryCode,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        var candidates = new List<(Guid Id, string DistrictCode, bool ExactOrientation)>();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT id, district_code,
                   (municipality_part_normalized = coalesce(f_unaccent(lower(btrim($2))), '')
                    AND locality_detail_normalized = coalesce(f_unaccent(lower(btrim($3))), '')) AS exact_orientation
            FROM stops
            WHERE municipality_normalized = coalesce(f_unaccent(lower(btrim($1))), '')
              AND country_code = $4
              AND (district_code = $5 OR district_code = '--' OR $5 = '--')
              AND (
                  (municipality_part_normalized = coalesce(f_unaccent(lower(btrim($2))), '')
                   AND locality_detail_normalized = coalesce(f_unaccent(lower(btrim($3))), ''))
                  OR
                  (municipality_part_normalized = coalesce(f_unaccent(lower(btrim($3))), '')
                   AND locality_detail_normalized = coalesce(f_unaccent(lower(btrim($2))), ''))
              );
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue(municipality);
            cmd.Parameters.AddWithValue((object?)municipalityPart ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)localityDetail ?? DBNull.Value);
            cmd.Parameters.AddWithValue(countryCode);
            cmd.Parameters.AddWithValue(districtCode);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                candidates.Add((reader.GetGuid(0), reader.GetString(1), reader.GetBoolean(2)));
            }
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        if (districtCode != "--")
        {
            var exactDistrict = candidates
                .Where(c => c.DistrictCode == districtCode)
                .OrderBy(c => c.ExactOrientation ? 0 : 1)
                .ToList();

            if (exactDistrict.Count > 0)
            {
                return exactDistrict[0].Id;
            }

            if (candidates.Count != 1)
            {
                return null;
            }

            var candidate = candidates[0];

            await using (var updateCmd = new NpgsqlCommand(
                "UPDATE stops SET district_code = $1 WHERE id = $2;", conn, tx))
            {
                updateCmd.Parameters.AddWithValue(districtCode);
                updateCmd.Parameters.AddWithValue(candidate.Id);
                await updateCmd.ExecuteNonQueryAsync(ct);
            }

            _logger.LogDebug(
                "Zastávka {Municipality} ({LocalityDetail}): doplněn district_code '{DistrictCode}' k existujícímu řádku {StopId}.",
                municipality,
                localityDetail,
                districtCode,
                candidate.Id);

            return candidate.Id;
        }

        var realDistricts = candidates
            .Select(c => c.DistrictCode)
            .Where(d => d != "--")
            .Distinct()
            .ToList();

        if (realDistricts.Count > 1)
        {
            var unknownDistrict = candidates.FirstOrDefault(c => c.DistrictCode == "--");
            return unknownDistrict.Id != Guid.Empty ? unknownDistrict.Id : null;
        }

        var best = candidates
            .OrderBy(c => c.DistrictCode == "--" ? 1 : 0)
            .ThenBy(c => c.ExactOrientation ? 0 : 1)
            .First();

        return best.Id;
    }

    private static string NormalizeCountryCode(string? stat)
    {
        var code = stat?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
        {
            return "CZ";
        }

        return code switch
        {
            "A" => "AT",
            "B" => "BE",
            "D" => "DE",
            "E" => "ES",
            "F" => "FR",
            "H" => "HU",
            "I" => "IT",
            "L" => "LU",
            "N" => "NO",
            "S" => "SE",
            "BIH" => "BA",
            "SLO" => "SI",
            "SRB" => "RS",
            _ when code.Length == 2 => code,
            _ => "XX"
        };
    }
}
