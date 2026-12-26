using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Infrastructure.Authentication.Google;

public static class GoogleAuthenticationExtensions
{
    public static AuthenticationBuilder AddFourwayGoogle(
        this AuthenticationBuilder builder,
        IConfiguration configuration,
        IHostEnvironment environment,
        AuthOptions authOptions)
    {
        var googleOptions = configuration
            .GetSection(GoogleAuthOptions.SectionName)
            .Get<GoogleAuthOptions>() ?? new GoogleAuthOptions();

        if (!googleOptions.IsConfigured)
        {
            return builder;
        }

        return builder.AddOAuth<GoogleOptions, FourwayGoogleHandler>(
            GoogleAuthDefaults.Scheme,
            GoogleDefaults.DisplayName,
            options =>
            {
                options.ClientId = googleOptions.ClientId;
                options.ClientSecret = googleOptions.ClientSecret;
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.CallbackPath = GoogleAuthDefaults.InternalCallbackPath;
                options.SaveTokens = false;
                options.UsePkce = true;
                options.AccessType = "online";

                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("email");
                options.Scope.Add("profile");

                options.CorrelationCookie.Name = GoogleAuthDefaults.CorrelationCookieName;
                options.CorrelationCookie.Path = "/";
                options.CorrelationCookie.HttpOnly = true;
                options.CorrelationCookie.IsEssential = true;
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.CorrelationCookie.SecurePolicy = environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;

                options.Events.OnCreatingTicket = context =>
                {
                    if (context.Identity is not null
                        && IsEmailVerified(context.User))
                    {
                        context.Identity.AddClaim(
                            new Claim(GoogleAuthDefaults.EmailVerifiedClaim, "true"));
                    }

                    return Task.CompletedTask;
                };

                options.Events.OnRemoteFailure = context =>
                {
                    var code = GetErrorCode(context.Failure);

                    context.Response.Redirect(AuthWebPaths.BuildErrorUrl(authOptions, code));
                    context.HandleResponse();
                    return Task.CompletedTask;
                };
            });
    }

    private static bool IsEmailVerified(JsonElement user)
    {
        if (!user.TryGetProperty("email_verified", out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) && parsed,
            _ => false
        };
    }

    private static string GetErrorCode(Exception? failure)
    {
        if (failure is AuthenticationFailureException authenticationFailure
            && string.Equals(
                authenticationFailure.Data["error"] as string,
                "access_denied",
                StringComparison.Ordinal))
        {
            return "google_cancelled";
        }

        var message = failure?.Message ?? string.Empty;
        if (message.Contains("state", StringComparison.OrdinalIgnoreCase)
            || message.Contains("correlation", StringComparison.OrdinalIgnoreCase))
        {
            return "invalid_callback";
        }

        return "google_error";
    }
}
