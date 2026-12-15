namespace Fourway.Core.Infrastructure.Authentication;

/// <summary>
/// Klíče ukládané do ochráněných OAuth authentication properties.
/// </summary>
internal static class AuthPropertyNames
{
    public const string ReturnUrl = "fourway.auth.return_url";
    public const string RememberMe = "fourway.auth.remember_me";
    public const string Mode = "fourway.auth.mode";
    public const string UserId = "fourway.auth.user_id";
}

internal static class AuthModes
{
    public const string SignIn = "sign_in";
    public const string Link = "link";
}
