namespace Fourway.Core.Infrastructure.Authentication;

public sealed class ApiKeyOptions
{
    public const string SectionName = "ApiKey";
    public const int MinimumLength = 32;

    public string Value { get; set; } = string.Empty;
}
