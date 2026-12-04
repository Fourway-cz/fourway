using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fourway.Core.Models;

public sealed class ImportRunConfiguration : IEntityTypeConfiguration<ImportRun>
{
    public void Configure(EntityTypeBuilder<ImportRun> builder)
    {
        builder.ToTable("import_runs", table =>
            table.HasCheckConstraint(
                "ck_import_runs_status",
                "status IN ('running', 'succeeded', 'partial', 'failed')"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SourceName).HasMaxLength(ImportRun.SourceNameMaxLength).IsRequired();
        builder.Property(x => x.StartedAt).IsRequired();
        builder.Property(x => x.CompletedAt);
        builder.Property(x => x.Status)
            .HasConversion(
                status => status.ToString().ToLowerInvariant(),
                value => Enum.Parse<ImportRunStatus>(value, ignoreCase: true))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.ProcessedPackages).IsRequired();
        builder.Property(x => x.ImportedPackages).IsRequired();
        builder.Property(x => x.SkippedPackages).IsRequired();
        builder.Property(x => x.FailedPackages).IsRequired();
        builder.Property(x => x.ErrorSummary).HasMaxLength(ImportRun.ErrorSummaryMaxLength);
        builder.HasIndex(x => x.StartedAt);
    }
}
