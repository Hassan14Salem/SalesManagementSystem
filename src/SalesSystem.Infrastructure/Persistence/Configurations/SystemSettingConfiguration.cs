using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Settings;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings", t =>
            t.HasCheckConstraint("CK_SystemSettings_Singleton", $"[SingletonKey] = '{SystemSetting.SingletonKeyValue}'"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SingletonKey).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.SingletonKey).IsUnique();

        // 1. Company Information
        builder.Property(x => x.CompanyNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CompanyNameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.LogoBytes).HasColumnType("varbinary(max)");
        builder.Property(x => x.LogoContentType).HasMaxLength(50);
        builder.Property(x => x.CompanyAddressAr).HasMaxLength(500);
        builder.Property(x => x.CompanyAddressEn).HasMaxLength(500);
        builder.Property(x => x.PrimaryPhone).HasMaxLength(50);
        builder.Property(x => x.SecondaryPhone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.Website).HasMaxLength(200);
        builder.Property(x => x.TaxRegistrationNumber).HasMaxLength(100);

        // 2 & 3. Financial & Financial Year
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.CurrencyNameAr).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CurrencyNameEn).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CurrencySymbol).HasMaxLength(15).IsRequired();

        // 4. Tax
        builder.Property(x => x.DefaultTaxRate).HasPrecision(5, 2);

        // 5 & 9. Localization & Preferences
        builder.Property(x => x.DefaultLanguage).HasMaxLength(10).IsRequired();
        builder.Property(x => x.DateFormat).HasMaxLength(30).IsRequired();
        builder.Property(x => x.BusinessTimeZoneId)
            .HasMaxLength(64)
            .IsRequired()
            .HasDefaultValue(SystemSetting.DefaultBusinessTimeZoneId);

        // 6. Invoice Settings
        builder.Property(x => x.SalesInvoicePrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PurchaseInvoicePrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.SalesReturnPrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PurchaseReturnPrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.InventoryTransferPrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReceiptPrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PaymentPrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.InvoiceHeaderTextAr).HasMaxLength(500);
        builder.Property(x => x.InvoiceHeaderTextEn).HasMaxLength(500);
        builder.Property(x => x.InvoiceFooterTextAr).HasMaxLength(500);
        builder.Property(x => x.InvoiceFooterTextEn).HasMaxLength(500);

        // 7. Inventory Settings
        builder.Property(x => x.DefaultMinimumStockThreshold).HasPrecision(18, 4);
        builder.Property(x => x.VehicleExpensePrefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DefaultVehicleWeeklyCustodyAmount).HasPrecision(18, 4);

        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
