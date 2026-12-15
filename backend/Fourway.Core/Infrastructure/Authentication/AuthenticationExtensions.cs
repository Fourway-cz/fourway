using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Fourway.Core.Infrastructure.Database;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Infrastructure.Authentication;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddAuthenticationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .Validate(options => Uri.TryCreate(options.PublicOrigin, UriKind.Absolute, out var origin)
                && origin is { Query.Length: 0, Fragment.Length: 0, UserInfo.Length: 0 }
                && origin.AbsolutePath == "/"
                && (environment.IsDevelopment() || origin.Scheme == Uri.UriSchemeHttps),
                "Auth:PublicOrigin must be an origin URL and use HTTPS outside development.")
            .ValidateOnStart();

        services.AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.Configure<PasswordHasherOptions>(options =>
            options.IterationCount = 220_000);

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
                options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "Fourway.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = RememberMeSession.IdleTimeout;
            options.SlidingExpiration = true;
            var onSigningIn = options.Events.OnSigningIn;
            options.Events.OnSigningIn = async context =>
            {
                await onSigningIn(context);
                await RememberMeSession.ConfigureCookieAsync(context);
            };

            var onValidatePrincipal = options.Events.OnValidatePrincipal;
            options.Events.OnValidatePrincipal = async context =>
            {
                await onValidatePrincipal(context);
                await RememberMeSession.ValidateCookieAsync(context);
            };

            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(
                AuthorizationPolicies.Authenticated,
                policy => policy.RequireAuthenticatedUser());
            options.AddPolicy(
                AuthorizationPolicies.Administrator,
                policy => policy.RequireRole("Administrator"));
        });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "Fourway.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicies.Authentication, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        var dataProtection = services.AddDataProtection().SetApplicationName("Fourway");
        var keyStoragePath = configuration["DataProtection:KeysPath"];
        var certificatePath = configuration["DataProtection:CertificatePath"];
        var certificatePassword = configuration["DataProtection:CertificatePassword"];

        if (environment.IsDevelopment())
        {
            if (!string.IsNullOrWhiteSpace(keyStoragePath))
            {
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyStoragePath));
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(keyStoragePath)
                || string.IsNullOrWhiteSpace(certificatePath)
                || string.IsNullOrWhiteSpace(certificatePassword))
            {
                throw new InvalidOperationException(
                    "Production requires persistent DataProtection:KeysPath and a PFX " +
                    "DataProtection:CertificatePath/CertificatePassword for key encryption.");
            }

            var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                certificatePath,
                certificatePassword,
                X509KeyStorageFlags.EphemeralKeySet);

            if (!certificate.HasPrivateKey
                || certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow
                || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            {
                certificate.Dispose();
                throw new InvalidOperationException(
                    "The Data Protection certificate must be valid and contain its private key.");
            }

            services.AddSingleton(certificate);
            dataProtection
                .PersistKeysToFileSystem(new DirectoryInfo(keyStoragePath))
                .ProtectKeysWithCertificate(certificate);
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;

            foreach (var network in configuration
                         .GetSection("ForwardedHeaders:KnownNetworks")
                         .Get<string[]>() ?? [])
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }

            foreach (var proxy in configuration
                         .GetSection("ForwardedHeaders:KnownProxies")
                         .Get<string[]>() ?? [])
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });

        return services;
    }
}

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string PublicOrigin { get; set; } = string.Empty;
}

public static class RateLimitPolicies
{
    public const string Authentication = "Authentication";
}
