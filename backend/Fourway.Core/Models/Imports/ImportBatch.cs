namespace Fourway.Core.Models;

/// <summary>
/// Jedna importovaná dávka konkrétního zdroje.
/// </summary>
/// <remarks>
/// Slouží k dohledatelnosti původu dat a mapování zdrojových identifikátorů
/// na kanonické entity.
/// </remarks>
public sealed class ImportBatch
{
    /// <summary>Maximální délka cesty ke zdrojovému souboru.</summary>
    public const int SourcePathMaxLength = 500;

    /// <summary>Maximální délka hashe zdrojového souboru.</summary>
    public const int FileHashMaxLength = 128;

    /// <summary>Maximální délka deklarované verze zdroje.</summary>
    public const int SourceVersionMaxLength = 10;

    /// <summary>Identifikátor dávky.</summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Běh, ve kterém byla dávka zpracována. Null je povoleno pro historické dávky.
    /// </summary>
    public Guid? ImportRunId { get; private set; }

    /// <summary>
    /// Cesta nebo identifikátor zdrojového souboru v době importu.
    /// </summary>
    public string SourcePath { get; private set; } = null!;

    /// <summary>
    /// Hash zdrojového souboru pro rozpoznání opakovaného importu.
    /// </summary>
    public string FileHash { get; private set; } = null!;

    /// <summary>
    /// Verze datového formátu deklarovaná zdrojem.
    /// </summary>
    public string SourceVersion { get; private set; } = null!;

    /// <summary>
    /// Datum exportu dávky z <c>VerzeJDF.txt</c>, pokud je uvedeno.
    /// </summary>
    public DateOnly? ExportedOn { get; private set; }

    /// <summary>
    /// Okamžik, kdy byla dávka uložena do databáze.
    /// </summary>
    public DateTimeOffset ImportedAt { get; private set; }

    // Pro EF Core. V doménovém kódu se nepoužívá.
    private ImportBatch()
    {
    }

    /// <summary>
    /// Vytvoří novou importní dávku.
    /// </summary>
    /// <param name="sourcePath">Cesta ke zdrojovému souboru.</param>
    /// <param name="fileHash">Hash zdrojového souboru.</param>
    /// <param name="sourceVersion">Verze formátu zdroje.</param>
    /// <param name="exportedOn">Datum exportu dávky, pokud je známé.</param>
    public ImportBatch(
        string sourcePath,
        string fileHash,
        string sourceVersion,
        DateOnly? exportedOn = null,
        Guid? importRunId = null)
    {
        Id = Guid.CreateVersion7();
        ImportRunId = importRunId;
        SourcePath = DomainValidation.Required(sourcePath, nameof(sourcePath), SourcePathMaxLength);
        FileHash = DomainValidation.Required(fileHash, nameof(fileHash), FileHashMaxLength);
        SourceVersion = DomainValidation.Required(sourceVersion, nameof(sourceVersion), SourceVersionMaxLength);
        ExportedOn = exportedOn;
        ImportedAt = DateTimeOffset.UtcNow;
    }
}
