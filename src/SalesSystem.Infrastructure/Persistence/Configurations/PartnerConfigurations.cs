using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.DetailedAddress).HasMaxLength(500);
        builder.Property(x => x.CreditLimit).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.NameAr);
        builder.HasIndex(x => x.NameEn);
        builder.HasIndex(x => new { x.AreaId, x.IsActive });
        builder.HasIndex(x => x.SalesRepresentativeId);

        builder.HasOne(x => x.Area)
            .WithMany(a => a.Customers)
            .HasForeignKey(x => x.AreaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CustomerSalesRepresentativeAssignmentConfiguration : IEntityTypeConfiguration<CustomerSalesRepresentativeAssignment>
{
    public void Configure(EntityTypeBuilder<CustomerSalesRepresentativeAssignment> builder)
    {
        builder.ToTable("CustomerSalesRepresentativeAssignments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.AssignedBy).HasMaxLength(100).IsRequired();
        builder.Property(x => x.EndedBy).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.CustomerId, x.IsCurrent });
        builder.HasIndex(x => x.SalesRepresentativeId);

        builder.HasOne(x => x.Customer)
            .WithMany(c => c.SalesRepresentativeAssignments)
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("Suppliers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.DetailedAddress).HasMaxLength(500);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.NameAr);
        builder.HasIndex(x => x.NameEn);
        builder.HasIndex(x => new { x.AreaId, x.IsActive });

        builder.HasOne(x => x.Area)
            .WithMany(a => a.Suppliers)
            .HasForeignKey(x => x.AreaId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
