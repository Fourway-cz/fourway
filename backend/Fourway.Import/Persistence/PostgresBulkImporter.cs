using System.Data;
using System.Globalization;
using Fourway.Core.Models;
using Fourway.Import.Normalization;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Fourway.Import.Persistence;

public sealed class PostgresBulkImporter : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PostgresBulkImporter> _logger;
    private readonly StopResolver _stopResolver;

    private readonly HashSet<string> _knownHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> _knownAgencies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> _knownServices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> _knownIdsSystems = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Dictionary<string, Guid> Cache, string Key)> _uncommittedCacheEntries = [];

    public PostgresBulkImporter(
        string connectionString,
        ILogger<PostgresBulkImporter> logger,
        StopResolver stopResolver)
    {
        _logger = logger;
        _stopResolver = stopResolver;

        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseNetTopologySuite();
        builder.MapEnum<AgencyLegalForm>("agency_legal_form");
        builder.MapEnum<RouteLineType>("route_line_type");
        builder.MapEnum<VehicleMode>("vehicle_mode");
        builder.MapEnum<StopKind>("stop_kind");
        builder.MapEnum<ServiceExceptionType>("service_exception_type");
        builder.MapEnum<WeekParity>("week_parity");

        _dataSource = builder.Build();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        await using (var cmd = new NpgsqlCommand("SELECT file_hash FROM import_batches;", conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                _knownHashes.Add(reader.GetString(0));
            }
        }

        await using (var cmd = new NpgsqlCommand("SELECT ico, id FROM agencies WHERE ico IS NOT NULL;", conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                _knownAgencies[reader.GetString(0)] = reader.GetGuid(1);
            }
        }

        await using (var cmd = new NpgsqlCommand("SELECT rule_hash, id FROM services;", conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                _knownServices[reader.GetString(0)] = reader.GetGuid(1);
            }
        }

        await using (var cmd = new NpgsqlCommand("SELECT code, id FROM ids_systems;", conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                _knownIdsSystems[reader.GetString(0)] = reader.GetGuid(1);
            }
        }

        _logger.LogInformation(
            "Načten stav databáze: {ImportedBatches} importovaných balíčků, {Agencies} dopravců, {Services} kalendářů, {IdsSystems} IDS.",
            _knownHashes.Count,
            _knownAgencies.Count,
            _knownServices.Count,
            _knownIdsSystems.Count);
    }

    public bool IsHashAlreadyImported(string hash) => _knownHashes.Contains(hash);

    public async Task<Guid> StartImportRunAsync(string sourceName, CancellationToken ct = default)
    {
        var run = new ImportRun(sourceName);
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO import_runs (
                id, source_name, started_at, status,
                processed_packages, imported_packages, skipped_packages, failed_packages
            )
            VALUES ($1, $2, $3, $4, 0, 0, 0, 0);
            """, conn);
        cmd.Parameters.AddWithValue(run.Id);
        cmd.Parameters.AddWithValue(run.SourceName);
        cmd.Parameters.AddWithValue(run.StartedAt);
        cmd.Parameters.AddWithValue(run.Status.ToString().ToLowerInvariant());
        await cmd.ExecuteNonQueryAsync(ct);
        return run.Id;
    }

    public async Task CompleteImportRunAsync(
        Guid runId,
        ImportRunStatus status,
        int processedPackages,
        int importedPackages,
        int skippedPackages,
        int failedPackages,
        string? errorSummary = null,
        CancellationToken ct = default)
    {
        if (status == ImportRunStatus.Running)
        {
            throw new ArgumentException("Dokončený běh nemůže zůstat ve stavu Running.", nameof(status));
        }

        if (processedPackages < 0 || importedPackages < 0 || skippedPackages < 0 || failedPackages < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(processedPackages), "Počty balíčků nesmí být záporné.");
        }

        if (importedPackages + skippedPackages + failedPackages > processedPackages)
        {
            throw new ArgumentException("Součet výsledků balíčků nesmí překročit počet zpracovaných balíčků.");
        }

        if (errorSummary?.Length > ImportRun.ErrorSummaryMaxLength)
        {
            errorSummary = errorSummary[..ImportRun.ErrorSummaryMaxLength];
        }

        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE import_runs
            SET completed_at = $1,
                status = $2,
                processed_packages = $3,
                imported_packages = $4,
                skipped_packages = $5,
                failed_packages = $6,
                error_summary = $7
            WHERE id = $8 AND status = 'running';
            """, conn);
        cmd.Parameters.AddWithValue(DateTimeOffset.UtcNow);
        cmd.Parameters.AddWithValue(status.ToString().ToLowerInvariant());
        cmd.Parameters.AddWithValue(processedPackages);
        cmd.Parameters.AddWithValue(importedPackages);
        cmd.Parameters.AddWithValue(skippedPackages);
        cmd.Parameters.AddWithValue(failedPackages);
        cmd.Parameters.AddWithValue((object?)errorSummary ?? DBNull.Value);
        cmd.Parameters.AddWithValue(runId);

        if (await cmd.ExecuteNonQueryAsync(ct) != 1)
        {
            throw new InvalidOperationException($"Importní běh {runId} neexistuje nebo již byl dokončen.");
        }
    }

    public async Task ResetDatabaseAsync(CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            TRUNCATE TABLE
                agency_branches, agencies, examples, ids_systems, source_entity_refs, import_runs, import_batches,
                route_ids_info, route_stops, routes, service_exceptions, service_notes,
                service_patterns, services, stop_source_refs, stop_times, stops,
                trip_operators, trips
            RESTART IDENTITY CASCADE;
            """, conn);
        await cmd.ExecuteNonQueryAsync(ct);

        _knownHashes.Clear();
        _knownAgencies.Clear();
        _knownServices.Clear();
        _knownIdsSystems.Clear();
        _uncommittedCacheEntries.Clear();
    }

    public async Task ImportPackageAsync(
        NormalizedImportPackage package,
        Guid? importRunId,
        CancellationToken ct = default)
    {
        if (_knownHashes.Contains(package.FileHash))
        {
            return;
        }

        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        _uncommittedCacheEntries.Clear();

        try
        {
            var batch = new ImportBatch(
                sourcePath: package.SourcePath,
                fileHash: package.FileHash,
                sourceVersion: package.SourceVersion,
                exportedOn: package.ExportedOn,
                importRunId: importRunId);

            await using (var cmd = new NpgsqlCommand(
                """
                INSERT INTO import_batches (id, import_run_id, source_path, file_hash, source_version, exported_on, imported_at)
                VALUES ($1, $2, $3, $4, $5, $6, $7);
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue(batch.Id);
                cmd.Parameters.AddWithValue(batch.ImportRunId.HasValue ? batch.ImportRunId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue(batch.SourcePath);
                cmd.Parameters.AddWithValue(batch.FileHash);
                cmd.Parameters.AddWithValue(batch.SourceVersion);
                cmd.Parameters.AddWithValue(batch.ExportedOn.HasValue ? batch.ExportedOn.Value : DBNull.Value);
                cmd.Parameters.AddWithValue(batch.ImportedAt);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            var sourceEntityRefs = new List<SourceEntityReference>();
            var agencyMap = new Dictionary<int, Guid>();
            foreach (var agency in package.Agencies)
            {
                var resolvedAgencyId = await ResolveAgencyAsync(agency, conn, tx, ct);
                agencyMap[agency.SourceBranchNumber] = resolvedAgencyId;
            }
            sourceEntityRefs.AddRange(package.Agencies
                .GroupBy(x => x.SourceBranchNumber)
                .Select(group => new SourceEntityReference(
                    batch.Id,
                    "agency",
                    group.Key.ToString(CultureInfo.InvariantCulture),
                    agencyMap[group.Key])));

            var stopMap = new Dictionary<int, Guid>();
            var stopSourceRefs = new List<StopSourceRef>();
            foreach (var sourceStop in package.Stops)
            {
                var stopId = await _stopResolver.ResolveAsync(sourceStop.Stop, conn, tx, ct);
                stopMap[sourceStop.SourceStopNumber] = stopId;
                stopSourceRefs.Add(new StopSourceRef(batch.Id, sourceStop.SourceStopNumber, stopId));
            }
            sourceEntityRefs.AddRange(package.Stops
                .GroupBy(x => x.SourceStopNumber)
                .Select(group => new SourceEntityReference(
                    batch.Id,
                    "stop",
                    group.Key.ToString(CultureInfo.InvariantCulture),
                    stopMap[group.Key])));

            if (stopSourceRefs.Count > 0)
            {
                await using var writer = await conn.BeginBinaryImportAsync(
                    "COPY stop_source_refs (import_batch_id, source_stop_no, stop_id) FROM STDIN (FORMAT BINARY);", ct);
                foreach (var ssr in stopSourceRefs)
                {
                    await writer.StartRowAsync(ct);
                    await writer.WriteAsync(ssr.ImportBatchId, NpgsqlDbType.Uuid, ct);
                    await writer.WriteAsync(ssr.SourceStopNo, NpgsqlDbType.Integer, ct);
                    await writer.WriteAsync(ssr.StopId, NpgsqlDbType.Uuid, ct);
                }
                await writer.CompleteAsync(ct);
            }

            var normalizedRoute = package.Route;
            if (!agencyMap.TryGetValue(normalizedRoute.AgencyBranchNumber, out var agencyId))
            {
                throw new InvalidDataException(
                    $"Pro linku '{normalizedRoute.LicenseNumber}' nebyl normalizován dopravce {normalizedRoute.AgencyBranchNumber}.");
            }

            await using (var cmd = new NpgsqlCommand(
                "DELETE FROM routes WHERE license_number = $1 AND variant = $2 AND valid_from = $3;", conn, tx))
            {
                cmd.Parameters.AddWithValue(normalizedRoute.LicenseNumber);
                cmd.Parameters.AddWithValue(normalizedRoute.Variant);
                cmd.Parameters.AddWithValue(normalizedRoute.ValidFrom);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            var route = new Route(
                licenseNumber: normalizedRoute.LicenseNumber,
                variant: normalizedRoute.Variant,
                validFrom: normalizedRoute.ValidFrom,
                validTo: normalizedRoute.ValidTo,
                importBatchId: batch.Id,
                agencyId: agencyId,
                name: normalizedRoute.Name,
                lineType: normalizedRoute.LineType,
                vehicleMode: normalizedRoute.VehicleMode,
                gtfsRouteType: null,
                oneWay: normalizedRoute.OneWay,
                licenseRef: normalizedRoute.LicenseRef,
                licenseValidFrom: normalizedRoute.LicenseValidFrom,
                licenseValidTo: normalizedRoute.LicenseValidTo,
                approvingAuthority: normalizedRoute.ApprovingAuthority);
            var routeExternalId = BuildRouteExternalId(route);

            await using (var cmd = new NpgsqlCommand(
                """
                INSERT INTO routes (
                    id, license_number, variant, valid_from, valid_to, import_batch_id,
                    agency_id, name, line_type, vehicle_mode, gtfs_route_type, one_way,
                    license_ref, license_valid_from, license_valid_to, approving_authority)
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16);
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue(route.Id);
                cmd.Parameters.AddWithValue(route.LicenseNumber);
                cmd.Parameters.AddWithValue(route.Variant);
                cmd.Parameters.AddWithValue(route.ValidFrom);
                cmd.Parameters.AddWithValue(route.ValidTo.HasValue ? route.ValidTo.Value : DBNull.Value);
                cmd.Parameters.AddWithValue(route.ImportBatchId);
                cmd.Parameters.AddWithValue(route.AgencyId);
                cmd.Parameters.AddWithValue(route.Name);
                cmd.Parameters.AddWithValue(route.LineType);
                cmd.Parameters.AddWithValue(route.VehicleMode);
                cmd.Parameters.AddWithValue(route.GtfsRouteType.HasValue ? route.GtfsRouteType.Value : DBNull.Value);
                cmd.Parameters.AddWithValue(route.OneWay);
                cmd.Parameters.AddWithValue((object?)route.LicenseRef ?? DBNull.Value);
                cmd.Parameters.AddWithValue(route.LicenseValidFrom.HasValue ? route.LicenseValidFrom.Value : DBNull.Value);
                cmd.Parameters.AddWithValue(route.LicenseValidTo.HasValue ? route.LicenseValidTo.Value : DBNull.Value);
                cmd.Parameters.AddWithValue((object?)route.ApprovingAuthority ?? DBNull.Value);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            var routeStopMap = new Dictionary<int, RouteStop>();
            var routeStops = new List<RouteStop>();
            var missingRouteStops = 0;

            foreach (var routeStop in package.RouteStops)
            {
                if (!stopMap.TryGetValue(routeStop.SourceStopNumber, out var stopId))
                {
                    missingRouteStops++;
                    _logger.LogDebug(
                        "Balíček {ArchiveName}: přeskakuji zastávku trasy {RouteStopNumber}, zastávka {StopNumber} není v balíčku.",
                        package.SourcePath,
                        routeStop.Sequence,
                        routeStop.SourceStopNumber);
                    continue;
                }

                var canonicalRouteStop = new RouteStop(
                    routeId: route.Id,
                    sequence: routeStop.Sequence,
                    stopId: stopId,
                    tariffZones: routeStop.TariffZones,
                    requestStop: routeStop.RequestStop);

                routeStopMap[routeStop.Sequence] = canonicalRouteStop;
                routeStops.Add(canonicalRouteStop);
            }

            if (routeStops.Count > 0)
            {
                await using var rsWriter = await conn.BeginBinaryImportAsync(
                    "COPY route_stops (id, route_id, sequence, stop_id, tariff_zones) FROM STDIN (FORMAT BINARY);", ct);
                foreach (var rs in routeStops)
                {
                    await rsWriter.StartRowAsync(ct);
                    await rsWriter.WriteAsync(rs.Id, NpgsqlDbType.Uuid, ct);
                    await rsWriter.WriteAsync(rs.RouteId, NpgsqlDbType.Uuid, ct);
                    await rsWriter.WriteAsync(rs.Sequence, NpgsqlDbType.Integer, ct);
                    await rsWriter.WriteAsync(rs.StopId, NpgsqlDbType.Uuid, ct);
                    await rsWriter.WriteAsync(rs.TariffZones, NpgsqlDbType.Array | NpgsqlDbType.Text, ct);
                }
                await rsWriter.CompleteAsync(ct);
            }

            var tripsToInsert = new List<Trip>();
            var stopTimesToInsert = new List<StopTime>();
            var skippedPassThroughStopTimes = 0;
            var missingStopTimes = 0;

            foreach (var normalizedTrip in package.Trips)
            {
                var serviceId = await ResolveServiceAsync(normalizedTrip.Service, conn, tx, ct);
                var trip = new Trip(
                    routeId: route.Id,
                    tripNumber: normalizedTrip.TripNumber,
                    serviceId: serviceId,
                    wheelchairAccessible: normalizedTrip.Features.WheelchairAccessible,
                    bikesAllowed: normalizedTrip.Features.BikesAllowed,
                    localTransportExcluded: normalizedTrip.Features.LocalTransportExcluded);
                tripsToInsert.Add(trip);

                skippedPassThroughStopTimes += normalizedTrip.SkippedPassThroughStopTimes;
                var stopSequence = 1;
                foreach (var normalizedStopTime in normalizedTrip.StopTimes)
                {
                    if (!routeStopMap.TryGetValue(normalizedStopTime.RouteStopSequence, out var routeStop))
                    {
                        missingStopTimes++;
                        _logger.LogDebug(
                            "Balíček {ArchiveName}: přeskakuji čas zastavení spoje {TripNumber}, zastávka {StopNumber} není v trase.",
                            package.SourcePath,
                            normalizedTrip.TripNumber,
                            normalizedStopTime.RouteStopSequence);
                        continue;
                    }

                    var stopTime = new StopTime(
                        tripId: trip.Id,
                        stopSequence: stopSequence++,
                        routeStopId: routeStop.Id,
                        stopId: routeStop.StopId,
                        arrivalTime: normalizedStopTime.ArrivalTime,
                        departureTime: normalizedStopTime.DepartureTime,
                        arrivalTimeMax: normalizedStopTime.ArrivalTimeMax,
                        departureTimeMax: normalizedStopTime.DepartureTimeMax,
                        stopKind: normalizedStopTime.StopKind,
                        platformCode: normalizedStopTime.PlatformCode,
                        requestStop: normalizedStopTime.RequestStop,
                        boardFront: normalizedStopTime.BoardFront,
                        tariffKm: normalizedStopTime.TariffKm,
                        actualKm: normalizedStopTime.ActualKm);

                    stopTimesToInsert.Add(stopTime);
                }
            }

            if (missingRouteStops > 0)
            {
                _logger.LogWarning(
                    "Balíček {ArchiveName}: {SkippedCount} zastávek trasy odkazovalo na neznámou zastávku a bylo přeskočeno.",
                    package.SourcePath,
                    missingRouteStops);
            }

            if (missingStopTimes > 0)
            {
                _logger.LogWarning(
                    "Balíček {ArchiveName}: {SkippedCount} časů zastavení odkazovalo na neznámou zastávku trasy a bylo přeskočeno.",
                    package.SourcePath,
                    missingStopTimes);
            }

            if (skippedPassThroughStopTimes > 0)
            {
                _logger.LogDebug(
                    "Balíček {ArchiveName}: {SkippedCount} časů zastavení bylo přeskočeno (průjezd '<').",
                    package.SourcePath,
                    skippedPassThroughStopTimes);
            }

            if (tripsToInsert.Count > 0)
            {
                await using var tripWriter = await conn.BeginBinaryImportAsync(
                    "COPY trips (id, route_id, trip_number, service_id, wheelchair_accessible, bikes_allowed, local_transport_excluded) FROM STDIN (FORMAT BINARY);", ct);
                foreach (var trip in tripsToInsert)
                {
                    await tripWriter.StartRowAsync(ct);
                    await tripWriter.WriteAsync(trip.Id, NpgsqlDbType.Uuid, ct);
                    await tripWriter.WriteAsync(trip.RouteId, NpgsqlDbType.Uuid, ct);
                    await tripWriter.WriteAsync(trip.TripNumber, NpgsqlDbType.Integer, ct);
                    await tripWriter.WriteAsync(trip.ServiceId, NpgsqlDbType.Uuid, ct);
                    await tripWriter.WriteAsync(trip.WheelchairAccessible, NpgsqlDbType.Boolean, ct);
                    await tripWriter.WriteAsync(trip.BikesAllowed, NpgsqlDbType.Boolean, ct);
                    await tripWriter.WriteAsync(trip.LocalTransportExcluded, NpgsqlDbType.Boolean, ct);
                }
                await tripWriter.CompleteAsync(ct);
            }
            sourceEntityRefs.Add(new SourceEntityReference(
                batch.Id,
                "route",
                routeExternalId,
                route.Id));
            sourceEntityRefs.AddRange(tripsToInsert.Select(trip => new SourceEntityReference(
                batch.Id,
                "trip",
                $"{routeExternalId}:{trip.TripNumber.ToString(CultureInfo.InvariantCulture)}",
                trip.Id)));

            if (stopTimesToInsert.Count > 0)
            {
                await using var stWriter = await conn.BeginBinaryImportAsync(
                    """
                    COPY stop_times (
                        trip_id, stop_sequence, route_stop_id, stop_id, platform_code,
                        arrival_time, departure_time, arrival_time_max, departure_time_max,
                        stop_kind, request_stop, board_front, tariff_km, actual_km
                    ) FROM STDIN (FORMAT BINARY);
                    """, ct);

                foreach (var stopTime in stopTimesToInsert)
                {
                    await stWriter.StartRowAsync(ct);
                    await stWriter.WriteAsync(stopTime.TripId, NpgsqlDbType.Uuid, ct);
                    await stWriter.WriteAsync(stopTime.StopSequence, NpgsqlDbType.Integer, ct);
                    await stWriter.WriteAsync(stopTime.RouteStopId, NpgsqlDbType.Uuid, ct);
                    await stWriter.WriteAsync(stopTime.StopId, NpgsqlDbType.Uuid, ct);
                    await stWriter.WriteAsync(stopTime.PlatformCode, NpgsqlDbType.Varchar, ct);
                    await stWriter.WriteAsync(stopTime.ArrivalTime, NpgsqlDbType.Interval, ct);
                    await stWriter.WriteAsync(stopTime.DepartureTime, NpgsqlDbType.Interval, ct);
                    await stWriter.WriteAsync(stopTime.ArrivalTimeMax, NpgsqlDbType.Interval, ct);
                    await stWriter.WriteAsync(stopTime.DepartureTimeMax, NpgsqlDbType.Interval, ct);
                    await stWriter.WriteAsync(stopTime.StopKind, ct);
                    await stWriter.WriteAsync(stopTime.RequestStop, NpgsqlDbType.Boolean, ct);
                    await stWriter.WriteAsync(stopTime.BoardFront, NpgsqlDbType.Boolean, ct);
                    await stWriter.WriteAsync(stopTime.TariffKm, NpgsqlDbType.Integer, ct);
                    await stWriter.WriteAsync(stopTime.ActualKm, NpgsqlDbType.Integer, ct);
                }
                await stWriter.CompleteAsync(ct);
            }

            foreach (var normalizedIdsInfo in package.RouteIdsInfo)
            {
                var idsId = await ResolveIdsSystemAsync(normalizedIdsInfo.IdsSystemCode, conn, tx, ct);
                var idsInfo = new RouteIdsInfo(
                    routeId: route.Id,
                    idsSystemId: idsId,
                    publicNumber: normalizedIdsInfo.PublicNumber,
                    fullyIntegrated: normalizedIdsInfo.FullyIntegrated);

                await using var cmd = new NpgsqlCommand(
                    """
                    INSERT INTO route_ids_info (id, route_id, ids_system_id, public_number, fully_integrated)
                    VALUES ($1, $2, $3, $4, $5)
                    ON CONFLICT (route_id, ids_system_id) DO NOTHING;
                    """, conn, tx);
                cmd.Parameters.AddWithValue(idsInfo.Id);
                cmd.Parameters.AddWithValue(idsInfo.RouteId);
                cmd.Parameters.AddWithValue(idsInfo.IdsSystemId);
                cmd.Parameters.AddWithValue(idsInfo.PublicNumber);
                cmd.Parameters.AddWithValue(idsInfo.FullyIntegrated);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            if (sourceEntityRefs.Count > 0)
            {
                await using var writer = await conn.BeginBinaryImportAsync(
                    """
                    COPY source_entity_refs (import_batch_id, entity_type, external_id, entity_id)
                    FROM STDIN (FORMAT BINARY);
                    """, ct);
                foreach (var reference in sourceEntityRefs)
                {
                    await writer.StartRowAsync(ct);
                    await writer.WriteAsync(reference.ImportBatchId, NpgsqlDbType.Uuid, ct);
                    await writer.WriteAsync(reference.EntityType, NpgsqlDbType.Varchar, ct);
                    await writer.WriteAsync(reference.ExternalId, NpgsqlDbType.Varchar, ct);
                    await writer.WriteAsync(reference.EntityId, NpgsqlDbType.Uuid, ct);
                }
                await writer.CompleteAsync(ct);
            }

            await tx.CommitAsync(ct);
            _uncommittedCacheEntries.Clear();
            _knownHashes.Add(package.FileHash);
        }
        catch
        {
            foreach (var (cache, key) in _uncommittedCacheEntries)
            {
                cache.Remove(key);
            }
            _uncommittedCacheEntries.Clear();

            try
            {
                // Use None so that a cancelled token cannot prevent the rollback itself.
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackEx)
            {
                _logger.LogError(
                    rollbackEx,
                    "Rollback transakce pro balíček {ArchiveName} selhal.",
                    package.SourcePath);
            }

            throw;
        }
    }

    private async Task<Guid> ResolveAgencyAsync(
        NormalizedAgency agency,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        Guid agencyId;
        if (!string.IsNullOrWhiteSpace(agency.Ico) &&
            _knownAgencies.TryGetValue(agency.Ico, out var existingId))
        {
            agencyId = existingId;
        }
        else
        {
            var canonicalAgency = new Agency(
                ico: agency.Ico,
                dic: agency.Dic,
                name: agency.Name,
                legalForm: agency.LegalForm,
                personName: agency.PersonName);

            if (!string.IsNullOrWhiteSpace(canonicalAgency.Ico))
            {
                await using var cmd = new NpgsqlCommand(
                    """
                    INSERT INTO agencies (id, ico, dic, name, legal_form, person_name)
                    VALUES ($1, $2, $3, $4, $5, $6)
                    ON CONFLICT (ico) DO UPDATE SET name = EXCLUDED.name
                    RETURNING id;
                    """, conn, tx);

                cmd.Parameters.AddWithValue(canonicalAgency.Id);
                cmd.Parameters.AddWithValue(canonicalAgency.Ico);
                cmd.Parameters.AddWithValue((object?)canonicalAgency.Dic ?? DBNull.Value);
                cmd.Parameters.AddWithValue(canonicalAgency.Name);
                cmd.Parameters.AddWithValue(canonicalAgency.LegalForm);
                cmd.Parameters.AddWithValue((object?)canonicalAgency.PersonName ?? DBNull.Value);

                agencyId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;
                TrackCacheEntry(_knownAgencies, canonicalAgency.Ico, agencyId);
            }
            else
            {
                await using var cmd = new NpgsqlCommand(
                    """
                    INSERT INTO agencies (id, ico, dic, name, legal_form, person_name)
                    VALUES ($1, $2, $3, $4, $5, $6)
                    RETURNING id;
                    """, conn, tx);

                cmd.Parameters.AddWithValue(canonicalAgency.Id);
                cmd.Parameters.AddWithValue(DBNull.Value);
                cmd.Parameters.AddWithValue((object?)canonicalAgency.Dic ?? DBNull.Value);
                cmd.Parameters.AddWithValue(canonicalAgency.Name);
                cmd.Parameters.AddWithValue(canonicalAgency.LegalForm);
                cmd.Parameters.AddWithValue((object?)canonicalAgency.PersonName ?? DBNull.Value);
                agencyId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;
            }
        }

        if (HasBranchDetails(agency))
        {
            await using var branchCmd = new NpgsqlCommand(
                """
                INSERT INTO agency_branches (
                    id, agency_id, branch_number, address, phone_prefix, phone1, phone2, fax, email, web
                )
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)
                ON CONFLICT (agency_id, branch_number) DO UPDATE SET
                    address = COALESCE(EXCLUDED.address, agency_branches.address),
                    phone_prefix = COALESCE(EXCLUDED.phone_prefix, agency_branches.phone_prefix),
                    phone1 = COALESCE(EXCLUDED.phone1, agency_branches.phone1),
                    phone2 = COALESCE(EXCLUDED.phone2, agency_branches.phone2),
                    fax = COALESCE(EXCLUDED.fax, agency_branches.fax),
                    email = COALESCE(EXCLUDED.email, agency_branches.email),
                    web = COALESCE(EXCLUDED.web, agency_branches.web);
                """, conn, tx);
            branchCmd.Parameters.AddWithValue(Guid.CreateVersion7());
            branchCmd.Parameters.AddWithValue(agencyId);
            branchCmd.Parameters.AddWithValue(agency.SourceBranchNumber);
            branchCmd.Parameters.AddWithValue((object?)agency.Address ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.PhonePrefix ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.Phone1 ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.Phone2 ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.Fax ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.Email ?? DBNull.Value);
            branchCmd.Parameters.AddWithValue((object?)agency.Web ?? DBNull.Value);
            await branchCmd.ExecuteNonQueryAsync(ct);
        }

        return agencyId;
    }

    private static bool HasBranchDetails(NormalizedAgency agency) =>
        agency.Address is not null ||
        agency.PhonePrefix is not null ||
        agency.Phone1 is not null ||
        agency.Phone2 is not null ||
        agency.Fax is not null ||
        agency.Email is not null ||
        agency.Web is not null;

    private static string BuildRouteExternalId(Route route) =>
        $"{route.LicenseNumber}:{route.Variant.ToString(CultureInfo.InvariantCulture)}:{route.ValidFrom:yyyy-MM-dd}";

    private async Task<Guid> ResolveServiceAsync(
        Service service,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        if (_knownServices.TryGetValue(service.RuleHash, out var existingId))
        {
            return existingId;
        }

        var serviceId = service.Id;

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO services (id, rule_hash)
            VALUES ($1, $2)
            ON CONFLICT (rule_hash) DO NOTHING
            RETURNING id;
            """, conn, tx);
        cmd.Parameters.AddWithValue(serviceId);
        cmd.Parameters.AddWithValue(service.RuleHash);

        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is Guid returnedId)
        {
            serviceId = returnedId;

            if (service.Patterns.Count > 0)
            {
                await using var pWriter = await conn.BeginBinaryImportAsync(
                    """
                    COPY service_patterns (
                        id, service_id, monday, tuesday, wednesday, thursday, friday, saturday, sunday,
                        valid_from, valid_to, week_parity, parity_anchor
                    ) FROM STDIN (FORMAT BINARY);
                    """, ct);

                foreach (var p in service.Patterns)
                {
                    await pWriter.StartRowAsync(ct);
                    await pWriter.WriteAsync(p.Id, NpgsqlDbType.Uuid, ct);
                    await pWriter.WriteAsync(serviceId, NpgsqlDbType.Uuid, ct);
                    await pWriter.WriteAsync(p.Monday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Tuesday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Wednesday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Thursday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Friday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Saturday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.Sunday, NpgsqlDbType.Boolean, ct);
                    await pWriter.WriteAsync(p.ValidFrom, NpgsqlDbType.Date, ct);
                    await pWriter.WriteAsync(p.ValidTo, NpgsqlDbType.Date, ct);
                    await pWriter.WriteAsync(p.WeekParity, ct);
                    await pWriter.WriteAsync(p.ParityAnchor, NpgsqlDbType.Date, ct);
                }
                await pWriter.CompleteAsync(ct);
            }

            if (service.Exceptions.Count > 0)
            {
                await using var eWriter = await conn.BeginBinaryImportAsync(
                    "COPY service_exceptions (service_id, date, exception_type) FROM STDIN (FORMAT BINARY);", ct);

                foreach (var ex in service.Exceptions)
                {
                    await eWriter.StartRowAsync(ct);
                    await eWriter.WriteAsync(serviceId, NpgsqlDbType.Uuid, ct);
                    await eWriter.WriteAsync(ex.Date, NpgsqlDbType.Date, ct);
                    await eWriter.WriteAsync(ex.ExceptionType, ct);
                }
                await eWriter.CompleteAsync(ct);
            }
        }
        else
        {
            await using var queryCmd = new NpgsqlCommand("SELECT id FROM services WHERE rule_hash = $1;", conn, tx);
            queryCmd.Parameters.AddWithValue(service.RuleHash);
            serviceId = (Guid)(await queryCmd.ExecuteScalarAsync(ct))!;
        }

        TrackCacheEntry(_knownServices, service.RuleHash, serviceId);
        return serviceId;
    }

    private async Task<Guid> ResolveIdsSystemAsync(
        string code,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        if (_knownIdsSystems.TryGetValue(code, out var existingId))
        {
            return existingId;
        }

        var idsSystem = new IdsSystem(code, $"IDS {code}");
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO ids_systems (id, code, name)
            VALUES ($1, $2, $3)
            ON CONFLICT (code) DO NOTHING
            RETURNING id;
            """, conn, tx);
        cmd.Parameters.AddWithValue(idsSystem.Id);
        cmd.Parameters.AddWithValue(idsSystem.Code);
        cmd.Parameters.AddWithValue((object?)idsSystem.Name ?? DBNull.Value);

        var res = await cmd.ExecuteScalarAsync(ct);
        var id = idsSystem.Id;
        if (res is Guid returnedId)
        {
            id = returnedId;
        }
        else
        {
            await using var queryCmd = new NpgsqlCommand("SELECT id FROM ids_systems WHERE code = $1;", conn, tx);
            queryCmd.Parameters.AddWithValue(code);
            id = (Guid)(await queryCmd.ExecuteScalarAsync(ct))!;
        }

        TrackCacheEntry(_knownIdsSystems, code, id);
        return id;
    }

    private void TrackCacheEntry(Dictionary<string, Guid> cache, string key, Guid id)
    {
        cache[key] = id;
        _uncommittedCacheEntries.Add((cache, key));
    }


    public async ValueTask DisposeAsync()
    {
        await _dataSource.DisposeAsync();
    }
}
