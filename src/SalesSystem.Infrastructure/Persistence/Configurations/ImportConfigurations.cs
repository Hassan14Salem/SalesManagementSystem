using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Import;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class DataImportJobConfiguration : IEntityTypeConfiguration<DataImportJob>
{
    public void Configure(EntityTypeBuilder<DataImportJob> builder)
    {
        builder.ToTable("DataImportJobs");
        builder.HasKey(j => j.Id);

        builder.Property(j => j.FileName).HasMaxLength(255).IsRequired();
        builder.Property(j => j.ErrorSummary).HasMaxLength(2000);
        builder.Property(j => j.CreatedBy).HasMaxLength(100);
        builder.Property(j => j.UpdatedBy).HasMaxLength(100);
        builder.Property(j => j.RowVersion).IsRowVersion();

        builder.HasIndex(j => new { j.ImportType, j.CreatedAtUtc });
        builder.HasIndex(j => j.Status);
    }
}
