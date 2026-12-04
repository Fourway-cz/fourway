namespace Fourway.Core.Models;

/// <summary>
/// Mapování identifikátoru entity v konkrétní dávce na kanonickou entitu Fourway.
/// </summary>
public sealed class SourceEntityReference
{
    public const int EntityTypeMaxLength = 30;
    public const int ExternalIdMaxLength = 300;

    public Guid ImportBatchId { get; private set; }
    public string EntityType { get; private set; } = null!;
    public string ExternalId { get; private set; } = null!;
    public Guid EntityId { get; private set; }

    private SourceEntityReference()
    {
    }

    public SourceEntityReference(
        Guid importBatchId,
        string entityType,
        string externalId,
        Guid entityId)
    {
        ImportBatchId = importBatchId;
        EntityType = DomainValidation.Required(entityType, nameof(entityType), EntityTypeMaxLength);
        ExternalId = DomainValidation.Required(externalId, nameof(externalId), ExternalIdMaxLength);
        EntityId = entityId;
    }
}
