using Fourway.Core.Infrastructure.Authentication.External;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fourway.Core.Tests.Identity;

/// <summary>
/// Lehký Identity kontext s SQLite. Úplný AppDbContext nejde použít, protože
/// jeho model vyžaduje PostGIS sloupce, které SQLite neumí namapovat.
/// </summary>
public sealed class TestIdentityDbContext(DbContextOptions<TestIdentityDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique();
    }
}

/// <summary>
/// Izolovaná Identity databáze pro testy pravidel externích identit.
/// </summary>
public sealed class IdentityTestHost : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;

    public IdentityTestHost()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddDbContext<TestIdentityDbContext>(
            options => options.UseSqlite(_connection));

        services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<TestIdentityDbContext>();

        services.AddScoped<DbContext>(provider =>
            provider.GetRequiredService<TestIdentityDbContext>());
        services.AddScoped<ExternalIdentityService>();

        _provider = services.BuildServiceProvider();

        using (var scope = _provider.CreateScope())
        {
            scope.ServiceProvider
                .GetRequiredService<TestIdentityDbContext>()
                .Database.EnsureCreated();
        }

        _scope = _provider.CreateAsyncScope();
    }

    public ExternalIdentityService Service =>
        _scope.ServiceProvider.GetRequiredService<ExternalIdentityService>();

    public UserManager<User> UserManager =>
        _scope.ServiceProvider.GetRequiredService<UserManager<User>>();

    public TestIdentityDbContext DbContext =>
        _scope.ServiceProvider.GetRequiredService<TestIdentityDbContext>();

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
