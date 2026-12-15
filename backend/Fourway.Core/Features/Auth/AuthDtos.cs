using System.ComponentModel.DataAnnotations;
using FastEndpoints;

namespace Fourway.Core.Features.Auth;

/// <summary>Údaje potřebné k registraci účtu.</summary>
public sealed record RegisterRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MinLength(12), MaxLength(128)]
    public required string Password { get; init; }
}

/// <summary>Údaje potřebné k přihlášení.</summary>
public sealed record LoginRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(128)]
    public required string Password { get; init; }

    public bool RememberMe { get; init; }
}

/// <summary>Údaje pro opětovné zaslání potvrzovacího e-mailu.</summary>
public sealed record ResendConfirmationRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Údaje o přihlášeném uživateli.</summary>
public sealed record CurrentUserResponse(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    IReadOnlyList<string> Roles);

/// <summary>Odpověď po požadavku na registraci nebo potvrzovací e-mail.</summary>
public sealed record RegistrationResponse(string Message);

/// <summary>Odpověď obsahující CSRF token pro další změnový požadavek.</summary>
public sealed record AntiforgeryTokenResponse(string RequestToken);

/// <summary>Údaje pro potvrzení e-mailové adresy odeslané v HTML formuláři.</summary>
public sealed record ConfirmEmailRequest
{
    [Required]
    public required string UserId { get; init; }

    [Required, MaxLength(4096)]
    public required string Code { get; init; }
}

/// <summary>Parametry potvrzovacího odkazu poslaného e-mailem.</summary>
public sealed record ConfirmEmailPageRequest(
    [property: QueryParam] string? UserId,
    [property: QueryParam] string? Code);

/// <summary>Odpověď potvrzující dokončení operace s účtem.</summary>
public sealed record AuthMessageResponse(string Message);
