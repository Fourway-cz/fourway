using FastEndpoints;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Features.Auth;

/// <summary>Vrátí údaje o aktuálně přihlášeném uživateli.</summary>
public sealed class GetCurrentUser(UserManager<User> userManager)
    : EndpointWithoutRequest<CurrentUserResponse>
{
    public override void Configure()
    {
        Get("/auth/me");
        Version(1);

        Summary(summary =>
        {
            summary.Summary = "Aktuální uživatel";
            summary.Description = "Vrátí základní údaje o přihlášeném uživateli.";
            summary.Response<CurrentUserResponse>(200, "Údaje o přihlášeném uživateli.");
            summary.Response(401, "Uživatel není přihlášen.");
        });
    }

    public override async Task HandleAsync(CancellationToken cancellationToken)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var user = await userManager.GetUserAsync(HttpContext.User);
        if (user is null)
        {
            await Send.UnauthorizedAsync(cancellationToken);
            return;
        }

        var roles = await userManager.GetRolesAsync(user);
        await Send.OkAsync(
            new CurrentUserResponse(
                user.Id,
                user.Email!,
                user.EmailConfirmed,
                roles.ToArray()),
            cancellation: cancellationToken);
    }
}
