using Microsoft.AspNetCore.Authentication.Google;

namespace Fourway.Core.Infrastructure.Authentication.Google;

/// <summary>
/// Konfigurace Google OAuth klienta. Tajnosti se předávají pouze z prostředí.
/// </summary>
public sealed class GoogleAuthOptions
{
    public const string SectionName = "Auth:Google";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public bool HasValues =>
        !string.IsNullOrWhiteSpace(ClientId) || !string.IsNullOrWhiteSpace(ClientSecret);

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public bool IsValid => !HasValues || IsConfigured;
}

public static class GoogleAuthDefaults
{
    public const string Scheme = GoogleDefaults.AuthenticationScheme;
    public const string Provider = "Google";
    public const string InternalCallbackPath = "/v1/auth/google/callback";
    public const string CompletionPath = "/v1/auth/google/complete";
    public const string EmailVerifiedClaim = "email_verified";
    public const string CorrelationCookieName = "Fourway.Google.Correlation";
}
