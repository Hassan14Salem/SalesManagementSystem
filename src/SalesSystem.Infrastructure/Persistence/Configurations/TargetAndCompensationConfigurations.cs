using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class SalesRepresentativeTargetConfiguration : IEntityTypeConfiguration<SalesRepresentativeTarget>
{
    public void Configure(EntityTypeBuilder<SalesRepresentativeTarget> builder)
    {
        builder.ToTable("SalesRepresentativeTargets");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Month1Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month2Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month3Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month4Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month5Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month6Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month7Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month8Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month9Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month10Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month11Amount).HasPrecision(18, 4);
        builder.Property(x => x.Month12Amount).HasPrecision(18, 4);
        builder.Property(x => x.AnnualTargetAmount).HasPrecision(18, 4);

        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.SupersededBy).HasMaxLength(100);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SalesRepresentativeId, x.FinancialYear, x.Version }).IsUnique();
        builder.HasIndex(x => new { x.SalesRepresentativeId, x.FinancialYear })
            .HasDatabaseName("UX_SalesRepresentativeTargets_Rep_Year_IsCurrent")
            .IsUnique()
            .HasFilter("[IsCurrent] = 1");
    }
}

public sealed class SalesRepresentativeSalaryConfiguration : IEntityTypeConfiguration<SalesRepresentativeSalary>
{
    public void Configure(EntityTypeBuilder<SalesRepresentativeSalary> builder)
    {
        builder.ToTable("SalesRepresentativeSalaries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.MonthlyBaseSalary).HasPrecision(18, 4);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SalesRepresentativeId, x.IsCurrent });
        builder.HasIndex(x => new { x.SalesRepresentativeId, x.EffectiveFromDate });
    }
}

public sealed class EmployeeSalaryConfiguration : IEntityTypeConfiguration<EmployeeSalary>
{
    public void Configure(EntityTypeBuilder<EmployeeSalary> builder)
    {
        builder.ToTable("EmployeeSalaries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.MonthlyBaseSalary).HasPrecision(18, 4);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.EmployeeId, x.IsCurrent });
        builder.HasIndex(x => new { x.EmployeeId, x.EffectiveFromDate });
    }
}

public sealed class SalesRepresentativeIncentiveConfiguration : IEntityTypeConfiguration<SalesRepresentativeIncentive>
{
    public void Configure(EntityTypeBuilder<SalesRepresentativeIncentive> builder)
    {
        builder.ToTable("SalesRepresentativeIncentives");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SalesRepresentativeId, x.Year, x.Month });
        builder.HasIndex(x => new { x.SalesRepresentativeId, x.TransactionDate });
    }
}

public sealed class EmployeeIncentiveConfiguration : IEntityTypeConfiguration<EmployeeIncentive>
{
    public void Configure(EntityTypeBuilder<EmployeeIncentive> builder)
    {
        builder.ToTable("EmployeeIncentives");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.EmployeeId, x.Year, x.Month });
        builder.HasIndex(x => new { x.EmployeeId, x.TransactionDate });
    }
}
