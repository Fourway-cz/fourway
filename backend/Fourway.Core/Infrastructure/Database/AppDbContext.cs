using System.Reflection;
using Fourway.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Npgsql.NameTranslation;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Infrastructure.Database;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    private static readonly NpgsqlSnakeCaseNameTranslator NameTranslator = new();

    public DbSet<Example> Examples => Set<Example>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRun> ImportRuns => Set<ImportRun>();
    public DbSet<SourceEntityReference> SourceEntityReferences => Set<SourceEntityReference>();
    public DbSet<Agency> Agencies => Set<Agency>();
    public DbSet<Route> Routes => Set<Route>();
    public DbSet<IdsSystem> IdsSystems => Set<IdsSystem>();
    public DbSet<RouteIdsInfo> RouteIdsInfos => Set<RouteIdsInfo>();
    public DbSet<Stop> Stops => Set<Stop>();
    public DbSet<StopSourceRef> StopSourceRefs => Set<StopSourceRef>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<ServicePattern> ServicePatterns => Set<ServicePattern>();
    public DbSet<ServiceException> ServiceExceptions => Set<ServiceException>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripOperator> TripOperators => Set<TripOperator>();
    public DbSet<StopTime> StopTimes => Set<StopTime>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("asp_net_users");
            entity.HasIndex(user => user.NormalizedEmail)
                .IsUnique()
                .HasDatabaseName("ix_asp_net_users_normalized_email");
        });

        modelBuilder.Entity<IdentityRole<Guid>>(entity =>
        {
            entity.ToTable("asp_net_roles");
            entity.HasIndex(role => role.NormalizedName)
                .HasDatabaseName("ix_asp_net_roles_normalized_name");
        });

        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("asp_net_user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("asp_net_user_logins");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("asp_net_user_roles");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("asp_net_user_tokens");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("asp_net_role_claims");

        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.HasPostgresExtension("unaccent");

        modelBuilder.HasPostgresEnum<ExampleStatus>(
            name: "example_status",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<AgencyLegalForm>(
            name: "agency_legal_form",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<RouteLineType>(
            name: "route_line_type",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<VehicleMode>(
            name: "vehicle_mode",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<StopKind>(
            name: "stop_kind",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<ServiceExceptionType>(
            name: "service_exception_type",
            nameTranslator: NameTranslator);
        modelBuilder.HasPostgresEnum<WeekParity>(
            name: "week_parity",
            nameTranslator: NameTranslator);

        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }
}
