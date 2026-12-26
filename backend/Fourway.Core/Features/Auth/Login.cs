using FastEndpoints;
using FluentValidation;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;

namespace Fourway.Core.Features.Auth;

public sealed class LoginValidator : Validator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256);

        RuleFor(request => request.Password)
            .NotEmpty()
            .MaximumLength(128);
    }
}

/// <summary>Ověří e-mail a heslo a vytvoří webovou autentizační cookie.</summary>
public sealed class Login(SignInManager<User> signInManager)
    : Endpoint<LoginRequest, AuthMessageResponse>
{
    public override void Configure()
    {
        Post("/auth/login");
        Version(1);
        AllowAnonymous();
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Přihlášení";
            summary.Description =
                "Přihlásí uživatele pomocí potvrzeného e-mailu a hesla. " +
                "Příznak remember_me může prodloužit přihlášení.";
            summary.Response<AuthMessageResponse>(200, "Uživatel je přihlášen.");
            summary.Response<ErrorResponse>(401, "Přihlašovací údaje nejsou platné.");
        });
    }

    public override async Task HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        RememberMeSession.SetRequested(HttpContext, request.RememberMe);

        var result = await signInManager.PasswordSignInAsync(
            request.Email.Trim(),
            request.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await HttpContext.Response.WriteAsJsonAsync(
                new ErrorResponse("E-mail nebo heslo není správné."),
                cancellationToken);
            return;
        }

        await Send.OkAsync(
            new AuthMessageResponse("Přihlášení proběhlo úspěšně."),
            cancellation: cancellationToken);
    }
}
