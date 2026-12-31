using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class SalesRepresentativeConfiguration : IEntityTypeConfiguration<SalesRepresentative>
{
    public void Configure(EntityTypeBuilder<SalesRepresentative> builder)
    {
        builder.ToTable("SalesRepresentatives");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("[UserId] IS NOT NULL");

        builder.HasOne(x => x.User)
            .WithOne(u => u.SalesRepresentative)
            .HasForeignKey<SalesRepresentative>(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("Warehouses");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Type).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique();

        // Enforce at SQL Server level that at most ONE Main Warehouse exists.
        builder.HasIndex(x => x.Type)
            .IsUnique()
            .HasFilter($"[Type] = {(int)WarehouseType.Main}");

        // Enforce at most one dedicated vehicle warehouse per sales representative.
        builder.HasIndex(x => x.SalesRepresentativeId)
            .IsUnique()
            .HasFilter("[SalesRepresentativeId] IS NOT NULL");

        builder.HasOne(x => x.SalesRepresentative)
            .WithOne(r => r.DedicatedWarehouse)
            .HasForeignKey<Warehouse>(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
