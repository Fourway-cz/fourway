using Fourway.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Fourway.Core.Tests.Infrastructure;

/// <summary>
/// Minimální SQLite model doménových entit. Úplný <c>AppDbContext</c> používá
/// PostgreSQL enumy, PostGIS a databázové funkce, které SQLite neumí.
/// </summary>
public sealed class TestDomainDbContext(DbContextOptions<TestDomainDbContext> options)
    : DbContext(options)
{
    public DbSet<Stop> Stops => Set<Stop>();
    public DbSet<Route> Routes => Set<Route>();
    public DbSet<RouteIdsInfo> RouteIdsInfos => Set<RouteIdsInfo>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<ServicePattern> ServicePatterns => Set<ServicePattern>();
    public DbSet<ServiceException> ServiceExceptions => Set<ServiceException>();
    public DbSet<ServiceNote> ServiceNotes => Set<ServiceNote>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<StopTime> StopTimes => Set<StopTime>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Stop>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Ignore(x => x.Location);
            entity.Ignore(x => x.DisplayName);
            entity.Ignore(x => x.HasLocation);
            entity.Ignore(x => x.MunicipalityNormalized);
            entity.Ignore(x => x.MunicipalityPartNormalized);
            entity.Ignore(x => x.LocalityDetailNormalized);
        });

        modelBuilder.Entity<Route>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<RouteIdsInfo>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<Service>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasMany(x => x.Patterns)
                .WithOne()
                .HasForeignKey(x => x.ServiceId);
            entity.HasMany(x => x.Exceptions)
                .WithOne()
                .HasForeignKey(x => x.ServiceId);
            entity.HasMany(x => x.Notes)
                .WithOne()
                .HasForeignKey(x => x.ServiceId);
        });

        modelBuilder.Entity<ServicePattern>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<ServiceException>(entity =>
        {
            entity.HasKey(x => new { x.ServiceId, x.Date });
        });

        modelBuilder.Entity<ServiceNote>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<Trip>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<StopTime>(entity =>
        {
            entity.HasKey(x => new { x.TripId, x.StopSequence });
            entity.Ignore(x => x.HasArrival);
            entity.Ignore(x => x.HasDeparture);
            entity.Ignore(x => x.IsPassThrough);
        });
    }
}

/// <summary>In-memory SQLite databáze sdílená jedním testem.</summary>
public sealed class CoreTestDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private CoreTestDatabase(SqliteConnection connection, TestDomainDbContext context)
    {
        _connection = connection;
        Context = context;
    }

    public TestDomainDbContext Context { get; }

    public static async Task<CoreTestDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<TestDomainDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new TestDomainDbContext(options);
        await context.Database.EnsureCreatedAsync();

        return new CoreTestDatabase(connection, context);
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
