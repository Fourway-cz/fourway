using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Fourway.Core.Infrastructure.Authentication.External;
using Fourway.Core.Infrastructure.Authentication.Google;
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
                && (environment.IsDevelopment() || origin.Scheme == Uri.UriSchemeHttps)
                && options.HasValidPublicApiPrefix,
                "Auth:PublicOrigin must be an origin URL and use HTTPS outside development; " +
                "Auth:PublicApiPrefix must be a path such as /api.")
            .ValidateOnStart();

        services.AddOptions<GoogleAuthOptions>()
            .Bind(configuration.GetSection(GoogleAuthOptions.SectionName))
            .Validate(
                options => options.IsValid,
                "Auth:Google must specify both ClientId and ClientSecret, or neither.")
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

        var authOptions = configuration
            .GetSection(AuthOptions.SectionName)
            .Get<AuthOptions>() ?? new AuthOptions();

        var authentication = services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
                options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            });

        authentication.AddIdentityCookies();
        authentication.AddFourwayGoogle(configuration, environment, authOptions);

        services.ConfigureExternalCookie(options =>
        {
            options.Cookie.Name = "Fourway.External";
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.Path = "/";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
            options.SlidingExpiration = false;
        });

        services.AddExternalIdentityServices();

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
            options.AddPolicy(RateLimitPolicies.Authentication, AuthenticationPartition);

            // OAuth callback zpracovává authentication middleware, ne FastEndpoints
            // endpoint, takže nemůže mít vlastní metadata. Global limiter proto
            // omezuje jen tuto cestu a ostatní požadavky nechává bez limitu.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                context => context.Request.Path.Equals(
                    new PathString(GoogleAuthDefaults.InternalCallbackPath),
                    StringComparison.OrdinalIgnoreCase)
                    ? AuthenticationPartition(context)
                    : RateLimitPartition.GetNoLimiter("none"));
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

    private static RateLimitPartition<string> AuthenticationPartition(HttpContext context) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
}

public sealed class AuthOptions
{
    public const string SectionName = "Auth";
    private const string DefaultPublicApiPrefix = "/api";

    public string PublicOrigin { get; set; } = string.Empty;

    /// <summary>
    /// Prefix, pod kterým Next.js proxy vystavuje backendové API.
    /// </summary>
    public string PublicApiPrefix { get; set; } = DefaultPublicApiPrefix;

    public bool HasValidPublicApiPrefix
    {
        get
        {
            if (string.IsNullOrWhiteSpace(PublicApiPrefix))
            {
                return true;
            }

            var value = PublicApiPrefix.Trim();
            return value.StartsWith('/')
                && !value.StartsWith("//", StringComparison.Ordinal)
                && !value.Contains('\\')
                && !value.Contains('?')
                && !value.Contains('#')
                && !value.Any(char.IsControl);
        }
    }

    public string BuildWebUrl(string relativePath)
    {
        var path = relativePath.StartsWith('/')
            ? relativePath
            : $"/{relativePath}";

        return $"{PublicOrigin.TrimEnd('/')}{path}";
    }

    public string BuildPublicApiUrl(string backendPath)
    {
        var prefix = NormalizePublicApiPrefix();
        var path = backendPath.StartsWith('/')
            ? backendPath
            : $"/{backendPath}";

        return BuildWebUrl($"{prefix}{path}");
    }

    private string NormalizePublicApiPrefix()
    {
        if (string.IsNullOrWhiteSpace(PublicApiPrefix))
        {
            return DefaultPublicApiPrefix;
        }

        var value = PublicApiPrefix.Trim();
        if (!value.StartsWith('/'))
        {
            value = $"/{value}";
        }

        value = value.TrimEnd('/');
        return value.Length == 0 ? string.Empty : value;
    }
}

public static class RateLimitPolicies
{
    public const string Authentication = "Authentication";
}
