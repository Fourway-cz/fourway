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

                if (sourceStop.ExternalIds is { Count: > 0 } externalIds)
                {
                    // Externí ID nejsou číselná (např. GTFS string ID),
                    // stop_source_refs proto nepoužijeme — odkaz jde
                    // pouze do source_entity_refs.
                    foreach (var externalId in externalIds)
                    {
                        sourceEntityRefs.Add(new SourceEntityReference(
                            batch.Id, "stop", externalId, stopId));
                    }
                }
                else
                {
                    stopSourceRefs.Add(new StopSourceRef(batch.Id, sourceStop.SourceStopNumber, stopId));
                    sourceEntityRefs.Add(new SourceEntityReference(
                        batch.Id,
                        "stop",
                        sourceStop.SourceStopNumber.ToString(CultureInfo.InvariantCulture),
                        stopId));
                }
            }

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

            var routeResolution = await ResolveRouteAsync(
                normalizedRoute,
                agencyId,
                batch.Id,
                package.AllowPublicRouteMatch
                    ? normalizedRoute.PublicNumber
                    : null,
                package.Route.ValidFrom,
                package.Route.ValidTo,
                conn,
                tx,
                ct);
            var routeId = routeResolution.RouteId;
            var routeExternalId = routeResolution.ExternalId;
            var mergedIntoExistingRoute = routeResolution.Merged;

            var existingTripNumbers = mergedIntoExistingRoute
                ? await LoadTripNumbersAsync(routeId, conn, tx, ct)
                : new HashSet<int>();

            // Při sloučení do existující linky (např. GTFS -> JDF) odstraníme
            // spoje dříve importované z GTFS, aby opakovaný import téhož
            // období nezpůsoboval duplicity.
            if (mergedIntoExistingRoute)
            {
                await using var cleanupCmd = new NpgsqlCommand(
                    """
                    DELETE FROM trips
                    WHERE route_id = $1
                      AND id IN (
                          SELECT entity_id FROM source_entity_refs
                          WHERE entity_type = 'trip' AND external_id LIKE 'gtfs:%');
                    """, conn, tx);
                cleanupCmd.Parameters.AddWithValue(routeId);
                var removedTrips = await cleanupCmd.ExecuteNonQueryAsync(ct);
                if (removedTrips > 0)
                {
                    _logger.LogInformation(
                        "Balíček {ArchiveName}: odstraněno {RemovedCount} dříve importovaných GTFS spojů z linky {RouteId}.",
                        package.SourcePath,
                        removedTrips,
                        routeId);
                }
            }

            var routeStopMap = new Dictionary<int, RouteStopRef>();
            var routeStops = new List<RouteStop>();
            var missingRouteStops = 0;
            var (reusableRouteStops, nextRouteStopSequence) = mergedIntoExistingRoute
                ? await LoadRouteStopsAsync(routeId, conn, tx, ct)
                : (new Dictionary<Guid, Queue<RouteStopRef>>(), 0);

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

                // U existující linky zkusíme zastávku napárovat na již
                // existující route_stop se stejným stop_id, abychom nerozšiřovali
                // trasu zbytečnými duplicity.
                if (mergedIntoExistingRoute &&
                    reusableRouteStops.TryGetValue(stopId, out var candidates) &&
                    candidates.Count > 0)
                {
                    routeStopMap[routeStop.Sequence] = candidates.Dequeue();
                    continue;
                }

                var canonicalRouteStop = new RouteStop(
                    routeId: routeId,
                    sequence: mergedIntoExistingRoute
                        ? ++nextRouteStopSequence
                        : routeStop.Sequence,
                    stopId: stopId,
                    tariffZones: routeStop.TariffZones,
                    requestStop: routeStop.RequestStop);

                routeStopMap[routeStop.Sequence] = new RouteStopRef(canonicalRouteStop.Id, stopId);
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
            var tripExternalIds = new Dictionary<Guid, string>();
            var skippedPassThroughStopTimes = 0;
            var missingStopTimes = 0;

            foreach (var normalizedTrip in package.Trips)
            {
                var serviceId = await ResolveServiceAsync(normalizedTrip.Service, conn, tx, ct);

                // Při sloučení do existující linky mohou čísla GTFS spojů
                // kolidovat s čísly z jiného zdroje — najdeme volné číslo.
                var tripNumber = normalizedTrip.TripNumber;
                while (!existingTripNumbers.Add(tripNumber))
                {
                    tripNumber++;
                }

                var trip = new Trip(
                    routeId: routeId,
                    tripNumber: tripNumber,
                    serviceId: serviceId,
                    wheelchairAccessible: normalizedTrip.Features.WheelchairAccessible,
                    bikesAllowed: normalizedTrip.Features.BikesAllowed,
                    localTransportExcluded: normalizedTrip.Features.LocalTransportExcluded);
                tripsToInsert.Add(trip);
                if (normalizedTrip.ExternalId is not null)
                {
                    tripExternalIds[trip.Id] = normalizedTrip.ExternalId;
                }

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
                routeId));
            sourceEntityRefs.AddRange(tripsToInsert.Select(trip => new SourceEntityReference(
                batch.Id,
                "trip",
                tripExternalIds.TryGetValue(trip.Id, out var extId)
                    ? extId
                    : $"{routeExternalId}:{trip.TripNumber.ToString(CultureInfo.InvariantCulture)}",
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
                    routeId: routeId,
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
        // Zdroje (zejména JDF Dopravci.txt) mohou obsahovat delší texty, než
        // unesou sloupce v DB — zkrátíme je na limit ještě před zápisem.
        agency = agency with
        {
            Ico = Truncate(agency.Ico, 20),
            Dic = Truncate(agency.Dic, 20),
            Name = Truncate(agency.Name, 200)!,
            PersonName = Truncate(agency.PersonName, 200),
            Address = Truncate(agency.Address, 300),
            PhonePrefix = Truncate(agency.PhonePrefix, 10),
            Phone1 = Truncate(agency.Phone1, 30),
            Phone2 = Truncate(agency.Phone2, 30),
            Fax = Truncate(agency.Fax, 30),
            Email = Truncate(agency.Email, 200),
            Web = Truncate(agency.Web, 300)
        };

        Guid agencyId;
        if (!string.IsNullOrWhiteSpace(agency.Ico) &&
            _knownAgencies.TryGetValue(agency.Ico, out var existingId))
        {
            agencyId = existingId;
        }
        else if (await TryFindAgencyAsync(
                     agency.Name, agency.Ico, conn, tx, ct) is { } agencyMatch)
        {
            agencyId = agencyMatch.Id;

            // Dopravce bez IČO (typicky GTFS agency.txt) se při pozdějším
            // importu JDF doplní o IČO, aby se linky z obou zdrojů sloučily.
            if (!string.IsNullOrWhiteSpace(agency.Ico) && agencyMatch.Ico is null)
            {
                await using var updateCmd = new NpgsqlCommand(
                    """
                    UPDATE agencies
                    SET ico = $2,
                        dic = COALESCE($3, dic),
                        name = $4,
                        legal_form = $5,
                        person_name = COALESCE($6, person_name)
                    WHERE id = $1;
                    """, conn, tx);
                updateCmd.Parameters.AddWithValue(agencyId);
                updateCmd.Parameters.AddWithValue(agency.Ico);
                updateCmd.Parameters.AddWithValue((object?)agency.Dic ?? DBNull.Value);
                updateCmd.Parameters.AddWithValue(agency.Name);
                updateCmd.Parameters.AddWithValue(agency.LegalForm);
                updateCmd.Parameters.AddWithValue((object?)agency.PersonName ?? DBNull.Value);
                await updateCmd.ExecuteNonQueryAsync(ct);
            }

            if (!string.IsNullOrWhiteSpace(agency.Ico))
            {
                TrackCacheEntry(_knownAgencies, agency.Ico, agencyId);
            }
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

    private static async Task<(Guid Id, string? Ico)?> TryFindAgencyAsync(
        string name,
        string? ico,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        // Normalizujeme název: malá písmena, interpunkce -> mezery a odstranění
        // zakončení právní formy (", a.s.", "s.r.o.", "v.o.s.", "k.s.", "spol.").
        // Tím se "Dopravní podnik města Hradec Králové, a.s." (GTFS) shoduje
        // s "Dopravní podnik města Hradec Králové" (JDF) a podobně.
        // Při shodě preferujeme záznam se stejným IČO, jinak záznam bez IČO,
        // aby se dal doplnit při importu druhého zdroje.
        await using var cmd = new NpgsqlCommand(
            """
            WITH norm AS (
                SELECT id, ico,
                       btrim(regexp_replace(
                           regexp_replace(lower(name), '[^a-zá-ž0-9]+', ' ', 'g'),
                           '(\\s+(spol|a|s|r|o|v|k))+$', '', 'g')) AS norm_name
                FROM agencies
            )
            SELECT id, ico FROM norm
            WHERE norm_name = (
                SELECT btrim(regexp_replace(
                    regexp_replace(lower($1), '[^a-zá-ž0-9]+', ' ', 'g'),
                    '(\\s+(spol|a|s|r|o|v|k))+$', '', 'g')))
              AND ($2::text IS NULL OR ico IS NULL OR ico = $2)
            ORDER BY
                CASE
                    WHEN $2::text IS NOT NULL AND ico = $2 THEN 0
                    WHEN ico IS NULL THEN 1
                    ELSE 2
                END,
                norm_name
            LIMIT 1;
            """, conn, tx);
        cmd.Parameters.AddWithValue(name);
        cmd.Parameters.AddWithValue((object?)ico ?? DBNull.Value);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return (reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        }

        return null;
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is not null && value.Length > maxLength ? value[..maxLength] : value;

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

    private sealed record RouteStopRef(Guid Id, Guid StopId);

    private sealed record RouteResolution(Guid RouteId, string ExternalId, bool Merged);

    private sealed record RouteMergeCandidate(
        Guid RouteId,
        string LicenseNumber,
        short Variant,
        DateOnly ValidFrom,
        string ExternalId);

    private sealed record RouteStopRow(Guid Id, int Sequence, Guid StopId);

    /// <summary>
    /// Vyřeší cílovou linku pro importovaný balíček.
    /// </summary>
    /// <remarks>
    /// Pořadí:
    /// <list type="number">
    /// <item>existuje-li linka se stejným klíčem
    /// (license_number, variant, valid_from), provedeme refresh — smazání
    /// a nový insert,</item>
    /// <item>pokud balíček umožňuje veřejné číslo (<c>publicRouteNumber</c>)
    /// a v DB existuje linka stejného dopravce se shodným veřejným číslem
    /// a překrývající se platností, sloučíme data do existující linky
    /// (duplicitní linka nevznikne),</item>
    /// <item>jinak se linka vytvoří nová.</item>
    /// </list>
    /// </remarks>
    private async Task<RouteResolution> ResolveRouteAsync(
        NormalizedRoute normalizedRoute,
        Guid agencyId,
        Guid importBatchId,
        string? publicRouteNumber,
        DateOnly packageValidFrom,
        DateOnly? packageValidTo,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        var exactExists = false;
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS(
                SELECT 1 FROM routes
                WHERE license_number = $1 AND variant = $2 AND valid_from = $3);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue(normalizedRoute.LicenseNumber);
            cmd.Parameters.AddWithValue(normalizedRoute.Variant);
            cmd.Parameters.AddWithValue(normalizedRoute.ValidFrom);
            exactExists = (bool)(await cmd.ExecuteScalarAsync(ct))!;
        }

        if (!exactExists && publicRouteNumber is not null)
        {
            var candidates = await FindRouteMergeCandidatesAsync(
                agencyId, publicRouteNumber, packageValidFrom, packageValidTo, conn, tx, ct);
            foreach (var match in candidates)
            {
                // Merge posouvá valid_from kandidáta na LEAST jeho a balíčku.
                // Pokud by tak vznikl klíč (license_number, variant, valid_from),
                // který už má jiná linka, unikátní index ix_routes_license_number_variant_valid_from
                // by update shodil — takového kandidáta přeskočíme.
                var mergedValidFrom = match.ValidFrom < normalizedRoute.ValidFrom
                    ? match.ValidFrom
                    : normalizedRoute.ValidFrom;
                if (mergedValidFrom != match.ValidFrom
                    && await RouteKeyExistsAsync(
                        match.LicenseNumber, match.Variant, mergedValidFrom, match.RouteId, conn, tx, ct))
                {
                    _logger.LogWarning(
                        "Sloučení linky {LicenseNumber} do {ExistingExternalId} přeskočeno: valid_from {MergedValidFrom} by kolidoval s jinou linkou.",
                        normalizedRoute.LicenseNumber,
                        match.ExternalId,
                        mergedValidFrom);
                    continue;
                }

                await UpdateMergedRouteAsync(
                    match.RouteId,
                    normalizedRoute,
                    conn,
                    tx,
                    ct);
                _logger.LogInformation(
                    "Linka {LicenseNumber} (veřejné číslo '{PublicNumber}') se sloučila do existující linky {ExistingExternalId}.",
                    normalizedRoute.LicenseNumber,
                    publicRouteNumber,
                    match.ExternalId);
                return new RouteResolution(match.RouteId, match.ExternalId, Merged: true);
            }
        }

        if (exactExists)
        {
            await using var deleteCmd = new NpgsqlCommand(
                "DELETE FROM routes WHERE license_number = $1 AND variant = $2 AND valid_from = $3;", conn, tx);
            deleteCmd.Parameters.AddWithValue(normalizedRoute.LicenseNumber);
            deleteCmd.Parameters.AddWithValue(normalizedRoute.Variant);
            deleteCmd.Parameters.AddWithValue(normalizedRoute.ValidFrom);
            await deleteCmd.ExecuteNonQueryAsync(ct);
        }

        var route = new Route(
            licenseNumber: normalizedRoute.LicenseNumber,
            variant: normalizedRoute.Variant,
            validFrom: normalizedRoute.ValidFrom,
            validTo: normalizedRoute.ValidTo,
            importBatchId: importBatchId,
            agencyId: agencyId,
            name: normalizedRoute.Name,
            lineType: normalizedRoute.LineType,
            vehicleMode: normalizedRoute.VehicleMode,
            gtfsRouteType: normalizedRoute.GtfsRouteType,
            oneWay: normalizedRoute.OneWay,
            licenseRef: normalizedRoute.LicenseRef,
            licenseValidFrom: normalizedRoute.LicenseValidFrom,
            licenseValidTo: normalizedRoute.LicenseValidTo,
            approvingAuthority: normalizedRoute.ApprovingAuthority,
            publicNumber: normalizedRoute.PublicNumber);
        var routeExternalId = BuildRouteExternalId(route);

        await using var insertCmd = new NpgsqlCommand(
            """
            INSERT INTO routes (
                id, license_number, variant, valid_from, valid_to, import_batch_id,
                agency_id, name, public_number, line_type, vehicle_mode, gtfs_route_type, one_way,
                license_ref, license_valid_from, license_valid_to, approving_authority)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17);
            """, conn, tx);
        insertCmd.Parameters.AddWithValue(route.Id);
        insertCmd.Parameters.AddWithValue(route.LicenseNumber);
        insertCmd.Parameters.AddWithValue(route.Variant);
        insertCmd.Parameters.AddWithValue(route.ValidFrom);
        insertCmd.Parameters.AddWithValue(route.ValidTo.HasValue ? route.ValidTo.Value : DBNull.Value);
        insertCmd.Parameters.AddWithValue(route.ImportBatchId);
        insertCmd.Parameters.AddWithValue(route.AgencyId);
        insertCmd.Parameters.AddWithValue(route.Name);
        insertCmd.Parameters.AddWithValue((object?)route.PublicNumber ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue(route.LineType);
        insertCmd.Parameters.AddWithValue(route.VehicleMode);
        insertCmd.Parameters.AddWithValue(route.GtfsRouteType.HasValue ? route.GtfsRouteType.Value : DBNull.Value);
        insertCmd.Parameters.AddWithValue(route.OneWay);
        insertCmd.Parameters.AddWithValue((object?)route.LicenseRef ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue(route.LicenseValidFrom.HasValue ? route.LicenseValidFrom.Value : DBNull.Value);
        insertCmd.Parameters.AddWithValue(route.LicenseValidTo.HasValue ? route.LicenseValidTo.Value : DBNull.Value);
        insertCmd.Parameters.AddWithValue((object?)route.ApprovingAuthority ?? DBNull.Value);
        await insertCmd.ExecuteNonQueryAsync(ct);

        return new RouteResolution(route.Id, routeExternalId, Merged: false);
    }

    /// <summary>
    /// Při sloučení balíčku do existující linky rozšíří platnost na sjednocení
    /// obou období a doplní chybějící veřejné číslo nebo GTFS route type.
    /// </summary>
    private static async Task UpdateMergedRouteAsync(
        Guid routeId,
        NormalizedRoute normalizedRoute,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE routes
            SET valid_from = LEAST(valid_from, $2::date),
                valid_to = CASE
                    WHEN valid_to IS NULL OR $3::date IS NULL THEN NULL
                    ELSE GREATEST(valid_to, $3::date)
                END,
                public_number = COALESCE(public_number, $4),
                gtfs_route_type = COALESCE(gtfs_route_type, $5::smallint),
                line_type = COALESCE($6::route_line_type, line_type),
                vehicle_mode = COALESCE($7::vehicle_mode, vehicle_mode)
            WHERE id = $1;
            """, conn, tx);
        cmd.Parameters.AddWithValue(routeId);
        cmd.Parameters.AddWithValue(normalizedRoute.ValidFrom);
        cmd.Parameters.AddWithValue(
            normalizedRoute.ValidTo.HasValue ? normalizedRoute.ValidTo.Value : DBNull.Value);
        cmd.Parameters.AddWithValue((object?)normalizedRoute.PublicNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue(
            normalizedRoute.GtfsRouteType.HasValue ? normalizedRoute.GtfsRouteType.Value : DBNull.Value);
        cmd.Parameters.AddWithValue(
            normalizedRoute.GtfsRouteType.HasValue
                ? normalizedRoute.LineType
                : (object)DBNull.Value);
        cmd.Parameters.AddWithValue(
            normalizedRoute.GtfsRouteType.HasValue
                ? normalizedRoute.VehicleMode
                : (object)DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Zkontroluje, zda už jiná linka (než <paramref name="excludeRouteId"/>)
    /// má zadaný klíč (license_number, variant, valid_from).
    /// </summary>
    private static async Task<bool> RouteKeyExistsAsync(
        string licenseNumber,
        short variant,
        DateOnly validFrom,
        Guid excludeRouteId,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS(
                SELECT 1 FROM routes
                WHERE license_number = $1 AND variant = $2 AND valid_from = $3
                  AND id <> $4);
            """, conn, tx);
        cmd.Parameters.AddWithValue(licenseNumber);
        cmd.Parameters.AddWithValue(variant);
        cmd.Parameters.AddWithValue(validFrom);
        cmd.Parameters.AddWithValue(excludeRouteId);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>
    /// Najde existující linky stejného dopravce podle veřejného čísla
    /// z <c>routes.public_number</c> nebo <c>route_ids_info</c>
    /// (přes libovolný systém IDS), jejichž platnost se překrývá s platností balíčku.
    /// </summary>
    private async Task<List<RouteMergeCandidate>> FindRouteMergeCandidatesAsync(
        Guid agencyId,
        string publicNumber,
        DateOnly packageValidFrom,
        DateOnly? packageValidTo,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT r.id, r.license_number, r.variant, r.valid_from
            FROM routes r
            WHERE r.agency_id = $1
              AND (
                  lower(r.public_number) = lower($2)
                  OR EXISTS (
                      SELECT 1
                      FROM route_ids_info ri
                      WHERE ri.route_id = r.id
                        AND lower(ri.public_number) = lower($2))
              )
              AND r.valid_from <= $4
              AND (r.valid_to IS NULL OR r.valid_to >= $3)
            ORDER BY r.valid_from DESC;
            """, conn, tx);
        cmd.Parameters.AddWithValue(agencyId);
        cmd.Parameters.AddWithValue(publicNumber);
        cmd.Parameters.AddWithValue(packageValidFrom);
        cmd.Parameters.AddWithValue(packageValidTo ?? DateOnly.MaxValue);

        var candidates = new List<RouteMergeCandidate>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var licenseNumber = reader.GetString(1);
            var variant = reader.GetInt16(2);
            var validFrom = DateOnly.FromDateTime(reader.GetDateTime(3));
            candidates.Add(new RouteMergeCandidate(
                reader.GetGuid(0),
                licenseNumber,
                variant,
                validFrom,
                $"{licenseNumber}:{variant}:{validFrom:yyyy-MM-dd}"));
        }

        return candidates;
    }

    private static async Task<HashSet<int>> LoadTripNumbersAsync(
        Guid routeId,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        var numbers = new HashSet<int>();
        await using var cmd = new NpgsqlCommand(
            "SELECT trip_number FROM trips WHERE route_id = $1;", conn, tx);
        cmd.Parameters.AddWithValue(routeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            numbers.Add(reader.GetInt32(0));
        }

        return numbers;
    }

    /// <summary>
    /// Načte existující zastávky trasy pro sloučení: mapování stop_id na
    /// frontu volných route_stopů (setřazené podle sequence) a maximální
    /// použitou sequence pro případné rozšíření trasy.
    /// </summary>
    private static async Task<(Dictionary<Guid, Queue<RouteStopRef>> ByStop, int MaxSequence)> LoadRouteStopsAsync(
        Guid routeId,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CancellationToken ct)
    {
        var rows = new List<RouteStopRow>();
        await using (var cmd = new NpgsqlCommand(
            "SELECT id, sequence, stop_id FROM route_stops WHERE route_id = $1 ORDER BY sequence;", conn, tx))
        {
            cmd.Parameters.AddWithValue(routeId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new RouteStopRow(reader.GetGuid(0), reader.GetInt32(1), reader.GetGuid(2)));
            }
        }

        var byStop = new Dictionary<Guid, Queue<RouteStopRef>>();
        foreach (var row in rows)
        {
            if (!byStop.TryGetValue(row.StopId, out var queue))
            {
                queue = new Queue<RouteStopRef>();
                byStop[row.StopId] = queue;
            }

            queue.Enqueue(new RouteStopRef(row.Id, row.StopId));
        }

        return (byStop, rows.Count == 0 ? 0 : rows[^1].Sequence);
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
