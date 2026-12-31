using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Financial;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class CashTreasuryConfiguration : IEntityTypeConfiguration<CashTreasury>
{
    public void Configure(EntityTypeBuilder<CashTreasury> builder)
    {
        builder.ToTable("CashTreasuries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.SingletonKey).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrentBalance).HasPrecision(18, 4);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.SingletonKey).IsUnique();
    }
}

public sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.ToTable("BankAccounts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BankNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.BankNameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AccountNumber).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Iban).HasMaxLength(60);
        builder.Property(x => x.BranchName).HasMaxLength(150);
        builder.Property(x => x.CurrentBalance).HasPrecision(18, 4);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.AccountNumber).IsUnique();
    }
}

public sealed class FinancialVoucherConfiguration : IEntityTypeConfiguration<FinancialVoucher>
{
    public void Configure(EntityTypeBuilder<FinancialVoucher> builder)
    {
        builder.ToTable("FinancialVouchers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.VoucherNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.ReferenceNumber).HasMaxLength(120);
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ApprovedBy).HasMaxLength(120);
        builder.Property(x => x.CancelledBy).HasMaxLength(120);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.VoucherNumber).IsUnique();
        builder.HasIndex(x => new { x.VoucherDate, x.Status, x.VoucherType });

        builder.HasOne(x => x.BankAccount)
            .WithMany()
            .HasForeignKey(x => x.BankAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DestinationBankAccount)
            .WithMany()
            .HasForeignKey(x => x.DestinationBankAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesInvoice)
            .WithMany()
            .HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Supplier)
            .WithMany()
            .HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SalesRepresentativeId, x.VoucherType, x.ExpenseCategory, x.Status });
        builder.HasIndex(x => new { x.EmployeeId, x.VoucherType, x.ExpenseCategory, x.Status });
    }
}

public sealed class FinancialTransactionConfiguration : IEntityTypeConfiguration<FinancialTransaction>
{
    public void Configure(EntityTypeBuilder<FinancialTransaction> builder)
    {
        builder.ToTable("FinancialTransactions");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.AccountNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AccountNameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.SignedAmount).HasPrecision(18, 4);
        builder.Property(x => x.BalanceAfter).HasPrecision(18, 4);
        builder.Property(x => x.RelatedPartyType).HasMaxLength(40);
        builder.Property(x => x.RelatedPartyNameAr).HasMaxLength(200);
        builder.Property(x => x.RelatedPartyNameEn).HasMaxLength(200);
        builder.Property(x => x.ReferenceType).HasMaxLength(60).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Username).HasMaxLength(120);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.ReferenceType, x.ReferenceId, x.TransactionType, x.AccountLeg, x.IsReversal })
            .IsUnique();
        builder.HasIndex(x => new { x.AccountType, x.BankAccountId, x.TransactionDateUtc });
        builder.HasIndex(x => new { x.TransactionDate, x.TransactionType });

        builder.HasOne(x => x.BankAccount)
            .WithMany()
            .HasForeignKey(x => x.BankAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
