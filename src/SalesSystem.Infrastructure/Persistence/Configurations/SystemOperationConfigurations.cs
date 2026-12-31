using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("DocumentSequences");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DocumentType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.Year)
            .IsRequired();

        builder.Property(x => x.Prefix)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.Digits)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.DocumentType, x.Year })
            .IsUnique();
    }
}

public sealed class DatabaseBackupRecordConfiguration : IEntityTypeConfiguration<DatabaseBackupRecord>
{
    public void Configure(EntityTypeBuilder<DatabaseBackupRecord> builder)
    {
        builder.ToTable("DatabaseBackupRecords");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FileName)
            .HasMaxLength(260)
            .IsRequired();

        builder.Property(x => x.FilePath)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(1000);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.Property(x => x.CreatedBy)
            .HasMaxLength(100);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.Status);
    }
}

public sealed class FinancialPeriodConfiguration : IEntityTypeConfiguration<FinancialPeriod>
{
    public void Configure(EntityTypeBuilder<FinancialPeriod> builder)
    {
        builder.ToTable("FinancialPeriods");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Year)
            .IsRequired();

        builder.Property(x => x.NameAr)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.NameEn)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.ClosedBy)
            .HasMaxLength(100);

        builder.Property(x => x.ClosingNotes)
            .HasMaxLength(500);

        builder.Property(x => x.TotalSalesRevenue).HasPrecision(18, 4);
        builder.Property(x => x.TotalSalesReturns).HasPrecision(18, 4);
        builder.Property(x => x.NetSalesRevenue).HasPrecision(18, 4);
        builder.Property(x => x.TotalCostOfGoodsSold).HasPrecision(18, 4);
        builder.Property(x => x.TotalGrossProfit).HasPrecision(18, 4);
        builder.Property(x => x.TotalExpenses).HasPrecision(18, 4);
        builder.Property(x => x.NetProfit).HasPrecision(18, 4);

        builder.Property(x => x.EndingReceivablesBalance).HasPrecision(18, 4);
        builder.Property(x => x.EndingPayablesBalance).HasPrecision(18, 4);
        builder.Property(x => x.EndingStockValuation).HasPrecision(18, 4);
        builder.Property(x => x.EndingTreasuryBalance).HasPrecision(18, 4);
        builder.Property(x => x.EndingBankBalance).HasPrecision(18, 4);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.Year)
            .IsUnique();

        builder.HasIndex(x => new { x.StartDate, x.EndDate });
        builder.HasIndex(x => x.Status);
    }
}
