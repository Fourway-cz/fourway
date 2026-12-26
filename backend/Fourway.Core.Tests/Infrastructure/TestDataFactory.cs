using Fourway.Core.Models;

namespace Fourway.Core.Tests.Infrastructure;

internal static class TestDataFactory
{
    public static Stop CreateStop(string municipality) => new(
        municipality,
        null,
        null,
        "AB",
        "CZ");

    public static Route CreateRoute(
        DateOnly? validFrom = null,
        DateOnly? validTo = null,
        string? publicNumber = null) => new(
        "L" + Guid.NewGuid().ToString("N")[..8],
        0,
        validFrom ?? new DateOnly(2026, 1, 1),
        validTo ?? new DateOnly(2026, 12, 31),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "Linka " + publicNumber,
        RouteLineType.Regional,
        VehicleMode.Bus,
        publicNumber: publicNumber);

    public static Service CreateService(
        bool monday = true,
        bool tuesday = false,
        bool wednesday = false,
        bool thursday = false,
        bool friday = false,
        bool saturday = false,
        bool sunday = false,
        DateOnly? validFrom = null,
        DateOnly? validTo = null)
    {
        var service = new Service();
        service.AddPattern(
            monday,
            tuesday,
            wednesday,
            thursday,
            friday,
            saturday,
            sunday,
            validFrom ?? new DateOnly(2026, 1, 1),
            validTo ?? new DateOnly(2026, 12, 31));
        return service;
    }

    public static Trip CreateTrip(Route route, Service service, int tripNumber = 1) =>
        new(route.Id, tripNumber, service.Id);

    public static StopTime CreateStopTime(
        Trip trip,
        int sequence,
        Stop stop,
        TimeSpan? arrival,
        TimeSpan? departure,
        StopKind stopKind = StopKind.Stops,
        string? platformCode = null) => new(
        trip.Id,
        sequence,
        Guid.NewGuid(),
        stop.Id,
        arrival,
        departure,
        stopKind: stopKind,
        platformCode: platformCode);

    public static RouteIdsInfo CreateIdsInfo(
        Route route,
        string publicNumber = "42",
        bool fullyIntegrated = true) => new(
        route.Id,
        Guid.NewGuid(),
        publicNumber,
        fullyIntegrated);
}
