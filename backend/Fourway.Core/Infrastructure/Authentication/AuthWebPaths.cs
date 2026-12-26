namespace Fourway.Core.Infrastructure.Authentication;

/// <summary>
/// Cesty webové aplikace, na které backend přesměrovává po dokončení OAuth toku.
/// </summary>
public static class AuthWebPaths
{
    public const string Login = "/prihlaseni";
    public const string ErrorParameter = "error";

    public static string BuildErrorUrl(AuthOptions authOptions, string errorCode) =>
        authOptions.BuildWebUrl(
            $"{Login}?{ErrorParameter}={Uri.EscapeDataString(errorCode)}");
}
