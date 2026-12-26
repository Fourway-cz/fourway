namespace Fourway.Core.Infrastructure.Authentication.External;

/// <summary>
/// Ověřená identita od externího poskytovatele. Vytváří ji až provider adaptér
/// po ověření podpisu, stavu a dalších bezpečnostních údajů.
/// </summary>
public sealed record VerifiedExternalIdentity(
    string Provider,
    string Subject,
    string Email,
    bool EmailVerified,
    string? DisplayName)
{
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Provider)
        && !string.IsNullOrWhiteSpace(Subject)
        && !string.IsNullOrWhiteSpace(Email)
        && Email.Length <= 256;
}
