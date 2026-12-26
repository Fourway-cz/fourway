namespace Fourway.Core.Infrastructure.Authentication;

/// <summary>
/// Ověřuje, že návratová adresa zůstává relativní cestou na webovém originu.
/// </summary>
public static class ReturnUrlValidation
{
    public const int MaxLength = 2048;

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = "/";

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var candidate = value.Trim();
        if (candidate.Length == 0
            || candidate.Length > MaxLength
            || candidate[0] != '/'
            || candidate.StartsWith("//", StringComparison.Ordinal)
            || candidate.Contains('\\')
            || candidate.Any(char.IsControl))
        {
            return false;
        }

        if (!Uri.TryCreate(candidate, UriKind.Relative, out _))
        {
            return false;
        }

        normalized = candidate;
        return true;
    }
}
