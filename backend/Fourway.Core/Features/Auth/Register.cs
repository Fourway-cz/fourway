using FastEndpoints;
using FluentValidation;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Email;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using System.Text;

namespace Fourway.Core.Features.Auth;

public sealed class RegisterValidator : Validator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256);

        RuleFor(request => request.Password)
            .NotEmpty()
            .MinimumLength(12)
            .MaximumLength(128);
    }
}

/// <summary>Vytvoří účet a odešle odkaz pro potvrzení e-mailové adresy.</summary>
public sealed class Register(
    UserManager<User> userManager,
    IEmailSender emailSender,
    IOptions<AuthOptions> authOptions) : Endpoint<RegisterRequest>
{
    private const string GenericResponse =
        "Pokud lze adresu použít, pošleme na ni e-mail s dalšími pokyny.";

    public override void Configure()
    {
        Post("/auth/register");
        Version(1);
        AllowAnonymous();
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Registrace účtu";
            summary.Description =
                "Vytvoří účet s nepotvrzenou e-mailovou adresou a odešle odkaz k jejímu potvrzení.";
            summary.Response<RegistrationResponse>(202, "Pokyny budou odeslány, pokud lze adresu použít.");
            summary.Response<ErrorResponse>(400, "Neplatné údaje.");
        });
    }

    public override async Task HandleAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = request.Email.Trim(),
            UserName = request.Email.Trim()
        };

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            var duplicate = result.Errors.Any(error =>
                error.Code is "DuplicateEmail" or "DuplicateUserName");

            if (duplicate)
            {
                await Send.ResponseAsync(
                    new RegistrationResponse(GenericResponse),
                    StatusCodes.Status202Accepted,
                    cancellation: cancellationToken);
                return;
            }

            await Send.ResponseAsync(
                new ErrorResponse(result.Errors.FirstOrDefault()?.Description ?? "Registrace se nezdařila."),
                StatusCodes.Status400BadRequest,
                cancellation: cancellationToken);
            return;
        }

        await SendConfirmationEmailAsync(user, cancellationToken);
        await Send.ResponseAsync(
            new RegistrationResponse(GenericResponse),
            StatusCodes.Status202Accepted,
            cancellation: cancellationToken);
    }

    private async Task SendConfirmationEmailAsync(
        User user,
        CancellationToken cancellationToken)
    {
        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var origin = authOptions.Value.PublicOrigin.TrimEnd('/');
        var confirmationUrl =
            $"{origin}/api/v1/auth/confirm-email?UserId={Uri.EscapeDataString(user.Id.ToString())}" +
            $"&code={Uri.EscapeDataString(encodedToken)}";
        var safeConfirmationUrl = HtmlEncoder.Default.Encode(confirmationUrl);

        await emailSender.SendAsync(
            user.Email!,
            "Potvrďte svou e-mailovou adresu",
            $"<p>Pokračujte kliknutím na tento odkaz:</p><p><a href=\"{safeConfirmationUrl}\">Potvrdit e-mail</a></p>",
            $"Pro potvrzení e-mailové adresy otevřete tento odkaz: {confirmationUrl}",
            cancellationToken);
    }
}
