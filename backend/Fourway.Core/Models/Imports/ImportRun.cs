namespace Fourway.Core.Models;

/// <summary>
/// Jeden naplánovaný běh importu jednoho datového zdroje.
/// </summary>
public sealed class ImportRun
{
    public const int SourceNameMaxLength = 100;
    public const int ErrorSummaryMaxLength = 2000;

    public Guid Id { get; private set; }
    public string SourceName { get; private set; } = null!;
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public ImportRunStatus Status { get; private set; }
    public int ProcessedPackages { get; private set; }
    public int ImportedPackages { get; private set; }
    public int SkippedPackages { get; private set; }
    public int FailedPackages { get; private set; }
    public string? ErrorSummary { get; private set; }

    private ImportRun()
    {
    }

    public ImportRun(string sourceName)
    {
        Id = Guid.CreateVersion7();
        SourceName = DomainValidation.Required(sourceName, nameof(sourceName), SourceNameMaxLength);
        StartedAt = DateTimeOffset.UtcNow;
        Status = ImportRunStatus.Running;
    }

    public void Complete(
        ImportRunStatus status,
        int processedPackages,
        int importedPackages,
        int skippedPackages,
        int failedPackages,
        string? errorSummary = null)
    {
        if (Status != ImportRunStatus.Running)
        {
            throw new InvalidOperationException("Importní běh již byl dokončen.");
        }

        if (status == ImportRunStatus.Running)
        {
            throw new ArgumentException("Dokončený běh nemůže zůstat ve stavu Running.", nameof(status));
        }

        ProcessedPackages = DomainValidation.NotNegative(processedPackages, nameof(processedPackages));
        ImportedPackages = DomainValidation.NotNegative(importedPackages, nameof(importedPackages));
        SkippedPackages = DomainValidation.NotNegative(skippedPackages, nameof(skippedPackages));
        FailedPackages = DomainValidation.NotNegative(failedPackages, nameof(failedPackages));
        if (ImportedPackages + SkippedPackages + FailedPackages > ProcessedPackages)
        {
            throw new ArgumentException("Součet výsledků balíčků nesmí překročit počet zpracovaných balíčků.");
        }
        ErrorSummary = DomainValidation.Optional(errorSummary, nameof(errorSummary), ErrorSummaryMaxLength);
        CompletedAt = DateTimeOffset.UtcNow;
        Status = status;
    }
}
