using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Infrastructure.Authentication;

internal static class RememberMeSession
{
    private const string RememberMeRequestKey = "Fourway.Auth.RememberMe";
    private const string SessionStartedAtKey = ".Fourway.Auth.SessionStartedAt";
    private static readonly TimeSpan MaximumLifetime = TimeSpan.FromDays(90);
    private static readonly TimeSpan ShortSessionLifetime = TimeSpan.FromHours(8);

    public static TimeSpan IdleTimeout { get; } = TimeSpan.FromDays(30);

    public static void SetRequested(HttpContext context, bool rememberMe) =>
        context.Items[RememberMeRequestKey] = rememberMe;

    public static Task ConfigureCookieAsync(CookieSigningInContext context)
    {
        if (!context.HttpContext.Items.TryGetValue(RememberMeRequestKey, out var value)
            || value is not bool rememberMe)
        {
            return Task.CompletedTask;
        }

        context.Properties.IsPersistent = rememberMe;

        if (rememberMe)
        {
            context.Properties.AllowRefresh = true;
            context.Properties.Items[SessionStartedAtKey] =
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            context.Properties.AllowRefresh = false;
            context.Properties.ExpiresUtc = DateTimeOffset.UtcNow.Add(ShortSessionLifetime);
            context.Properties.Items.Remove(SessionStartedAtKey);
        }

        return Task.CompletedTask;
    }

    public static async Task ValidateCookieAsync(CookieValidatePrincipalContext context)
    {
        if (context.Principal is null
            || !context.Properties.Items.TryGetValue(SessionStartedAtKey, out var value))
        {
            return;
        }

        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var unixTime)
            || unixTime < 0
            || unixTime > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            await RejectCookieAsync(context, "invalid session timestamp");
            return;
        }

        var startedAt = DateTimeOffset.FromUnixTimeSeconds(unixTime);
        var now = DateTimeOffset.UtcNow;
        if (startedAt > now || now - startedAt > MaximumLifetime)
        {
            await RejectCookieAsync(context, "session lifetime exceeded");
        }
    }

    private static async Task RejectCookieAsync(
        CookieValidatePrincipalContext context,
        string reason)
    {
        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Fourway.Core.Infrastructure.Authentication.RememberMeSession");
        logger.LogWarning("Rejected remembered authentication cookie: {Reason}.", reason);

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
    }
}
