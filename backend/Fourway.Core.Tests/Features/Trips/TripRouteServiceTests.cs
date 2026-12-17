using Fourway.Core.Infrastructure.Database;
using Fourway.Core.Models;
using Fourway.Core.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fourway.Core.Tests.Features.Trips;

public sealed class TripRouteServiceTests
{
    [Fact]
    public async Task GetByIdAsync_ReturnsNullForUnknownTrip()
    {
        await using var dbContext = CreateDbContext();
        var service = new TripRouteService(dbContext);

        var result = await service.GetByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTripWithEmptyStopList()
    {
        await using var dbContext = CreateDbContext();
        var route = CreateRoute();
        var trip = new Trip(route.Id, 1, Guid.NewGuid());
        dbContext.AddRange(route, trip);
        await dbContext.SaveChangesAsync();
        var service = new TripRouteService(dbContext);

        var result = await service.GetByIdAsync(trip.Id);

        Assert.NotNull(result);
        Assert.Equal(trip.Id, result.TripId);
        Assert.Equal(route.Id, result.RouteId);
        Assert.Empty(result.Stops);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsAllStopsInSequenceAndKeepsPassThroughAndOvernightTimes()
    {
        await using var dbContext = CreateDbContext();
        var route = CreateRoute(publicNumber: null);
        var trip = new Trip(route.Id, 15, Guid.NewGuid(), wheelchairAccessible: true, bikesAllowed: true);
        var firstStop = CreateStop("První");
        var middleStop = CreateStop("Prostřední");
        var firstRouteStop = new RouteStop(route.Id, 1, firstStop.Id);
        var middleRouteStop = new RouteStop(route.Id, 2, middleStop.Id);
        var lastRouteStop = new RouteStop(route.Id, 3, firstStop.Id);
        var notIntegrated = new RouteIdsInfo(route.Id, Guid.NewGuid(), "99", fullyIntegrated: false);
        var integrated = new RouteIdsInfo(route.Id, Guid.NewGuid(), "15", fullyIntegrated: true);
        dbContext.AddRange(
            route,
            trip,
            firstStop,
            middleStop,
            firstRouteStop,
            middleRouteStop,
            lastRouteStop,
            notIntegrated,
            integrated,
            new StopTime(
                trip.Id,
                3,
                lastRouteStop.Id,
                firstStop.Id,
                arrivalTime: TimeSpan.FromHours(26),
                departureTime: null),
            new StopTime(
                trip.Id,
                1,
                firstRouteStop.Id,
                firstStop.Id,
                arrivalTime: null,
                departureTime: TimeSpan.FromHours(23)),
            new StopTime(
                trip.Id,
                2,
                middleRouteStop.Id,
                middleStop.Id,
                arrivalTime: TimeSpan.FromHours(25),
                departureTime: TimeSpan.FromHours(25),
                stopKind: StopKind.PassesThrough));
        await dbContext.SaveChangesAsync();
        var service = new TripRouteService(dbContext);

        var result = await service.GetByIdAsync(trip.Id);

        Assert.NotNull(result);
        Assert.Equal(trip.Id, result.TripId);
        Assert.Equal(route.Id, result.RouteId);
        Assert.Equal("15", result.RouteNumber);
        Assert.Equal("15", result.PublicNumber);
        Assert.True(result.WheelchairAccessible);
        Assert.True(result.BikesAllowed);
        Assert.Collection(
            result.Stops,
            first =>
            {
                Assert.Equal(1, first.StopSequence);
                Assert.Equal(firstStop.Id, first.Stop.Id);
                Assert.Null(first.ArrivalTime);
                Assert.Equal(TimeSpan.FromHours(23), first.DepartureTime);
            },
            middle =>
            {
                Assert.Equal(2, middle.StopSequence);
                Assert.Equal(StopKind.PassesThrough, middle.StopKind);
                Assert.Equal(TimeSpan.FromHours(25), middle.ArrivalTime);
            },
            last =>
            {
                Assert.Equal(3, last.StopSequence);
                Assert.Equal(firstStop.Id, last.Stop.Id);
                Assert.Equal(TimeSpan.FromHours(26), last.ArrivalTime);
                Assert.Null(last.DepartureTime);
            });
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static Route CreateRoute(string? publicNumber = "5") => new(
        "LIC123",
        0,
        new DateOnly(2026, 1, 1),
        null,
        Guid.NewGuid(),
        Guid.NewGuid(),
        "Test route",
        RouteLineType.Urban,
        VehicleMode.Bus,
        publicNumber: publicNumber);

    private static Stop CreateStop(string municipality)
    {
        var stop = new Stop(municipality, null, null, "HK", "CZ");
        SetComputedValue(stop, nameof(Stop.MunicipalityNormalized), municipality.Trim().ToLowerInvariant());
        SetComputedValue(stop, nameof(Stop.MunicipalityPartNormalized), string.Empty);
        SetComputedValue(stop, nameof(Stop.LocalityDetailNormalized), string.Empty);
        return stop;
    }

    private static void SetComputedValue(Stop stop, string propertyName, string value) =>
        typeof(Stop).GetProperty(propertyName)!.SetValue(stop, value);
}