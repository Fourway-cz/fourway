using FastEndpoints;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Features.Auth;

/// <summary>Zruší aktuální webovou autentizační cookie.</summary>
public sealed class Logout : EndpointWithoutRequest<AuthMessageResponse>
{
    public override void Configure()
    {
        Post("/auth/logout");
        Version(1);

        Summary(summary =>
        {
            summary.Summary = "Odhlášení";
            summary.Description = "Zneplatní aktuální webovou autentizační cookie.";
            summary.Response<AuthMessageResponse>(200, "Uživatel je odhlášen.");
            summary.Response(401, "Uživatel není přihlášen.");
        });
    }

    public override async Task HandleAsync(CancellationToken cancellationToken)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        await Send.OkAsync(
            new AuthMessageResponse("Odhlášení proběhlo úspěšně."),
            cancellation: cancellationToken);
    }
}
