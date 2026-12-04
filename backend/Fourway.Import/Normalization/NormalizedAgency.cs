namespace Fourway.Import.Normalization;

public sealed record NormalizedAgency(
    int SourceBranchNumber,
    string? Ico,
    string? Dic,
    string Name,
    Fourway.Core.Models.AgencyLegalForm LegalForm,
    string? PersonName,
    string? Address,
    string? PhonePrefix,
    string? Phone1,
    string? Phone2,
    string? Fax,
    string? Email,
    string? Web);
