using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fourway.Core.Models;

public sealed class SourceEntityReferenceConfiguration : IEntityTypeConfiguration<SourceEntityReference>
{
    public void Configure(EntityTypeBuilder<SourceEntityReference> builder)
    {
        builder.ToTable("source_entity_refs");

        builder.HasKey(x => new { x.ImportBatchId, x.EntityType, x.ExternalId });
        builder.Property(x => x.ImportBatchId).IsRequired();
        builder.Property(x => x.EntityType)
            .HasMaxLength(SourceEntityReference.EntityTypeMaxLength)
            .IsRequired();
        builder.Property(x => x.ExternalId)
            .HasMaxLength(SourceEntityReference.ExternalIdMaxLength)
            .IsRequired();
        builder.Property(x => x.EntityId).IsRequired();

        builder.HasOne<ImportBatch>()
            .WithMany()
            .HasForeignKey(x => x.ImportBatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.EntityType, x.EntityId });
    }
}
