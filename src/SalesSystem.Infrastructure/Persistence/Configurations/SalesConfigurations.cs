using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable("SalesInvoices");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvoiceNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.GoodsSubtotal).HasPrecision(18, 4);
        builder.Property(x => x.HeaderDiscountValue).HasPrecision(18, 4);
        builder.Property(x => x.HeaderDiscountAmount).HasPrecision(18, 4);
        builder.Property(x => x.NetGoodsTotal).HasPrecision(18, 4);
        builder.Property(x => x.TotalSellingExpenses).HasPrecision(18, 4);
        builder.Property(x => x.TaxRate).HasPrecision(5, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 4);
        builder.Property(x => x.GrandTotal).HasPrecision(18, 4);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 4);
        builder.Property(x => x.RemainingAmount).HasPrecision(18, 4);
        builder.Property(x => x.TotalCostOfGoodsSold).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedSubtotalAmount).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedTaxAmount).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedTotalAmount).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedCostOfGoodsSold).HasPrecision(18, 4);
        builder.Property(x => x.NetHistoricalProfit).HasPrecision(18, 4);
        builder.Property(x => x.BankAccountName).HasMaxLength(200);
        builder.Property(x => x.PaymentReference).HasMaxLength(120);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ApprovedBy).HasMaxLength(100);
        builder.Property(x => x.CancelledBy).HasMaxLength(100);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.InvoiceNumber).IsUnique();
        builder.HasIndex(x => new { x.CustomerId, x.Status, x.InvoiceDate });
        builder.HasIndex(x => new { x.WarehouseId, x.InvoiceDate });

        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Warehouse)
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable("SalesInvoiceLines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.BaseQuantity).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedBaseQuantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4);
        builder.Property(x => x.DiscountValue).HasPrecision(18, 4);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 4);
        builder.Property(x => x.LineNetAmount).HasPrecision(18, 4);
        builder.Property(x => x.EffectiveNetAmount).HasPrecision(18, 4);
        builder.Property(x => x.UnitCostAtSale).HasPrecision(18, 4);
        builder.Property(x => x.TotalCostAtSale).HasPrecision(18, 4);
        builder.Property(x => x.LineProfitAtSale).HasPrecision(18, 4);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.SalesInvoice)
            .WithMany(i => i.Lines)
            .HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Product)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ProductBatch)
            .WithMany()
            .HasForeignKey(x => x.ProductBatchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Unit)
            .WithMany()
            .HasForeignKey(x => x.UnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalesInvoiceExpenseConfiguration : IEntityTypeConfiguration<SalesInvoiceExpense>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceExpense> builder)
    {
        builder.ToTable("SalesInvoiceExpenses");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 4);

        builder.HasOne(x => x.SalesInvoice)
            .WithMany(i => i.Expenses)
            .HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> builder)
    {
        builder.ToTable("SalesReturns");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReturnNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Subtotal).HasPrecision(18, 4);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 4);
        builder.Property(x => x.TotalReturnAmount).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedCostOfGoodsSold).HasPrecision(18, 4);
        builder.Property(x => x.ReceivableDeductionAmount).HasPrecision(18, 4);
        builder.Property(x => x.RefundPayableAmount).HasPrecision(18, 4);
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ApprovedBy).HasMaxLength(100);
        builder.Property(x => x.CancelledBy).HasMaxLength(100);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.ReturnNumber).IsUnique();
        builder.HasIndex(x => new { x.SalesInvoiceId, x.Status });

        builder.HasOne(x => x.SalesInvoice)
            .WithMany()
            .HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Warehouse)
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalesReturnLineConfiguration : IEntityTypeConfiguration<SalesReturnLine>
{
    public void Configure(EntityTypeBuilder<SalesReturnLine> builder)
    {
        builder.ToTable("SalesReturnLines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.BaseQuantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4);
        builder.Property(x => x.TaxRate).HasPrecision(5, 2);
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 4);
        builder.Property(x => x.LineTotal).HasPrecision(18, 4);
        builder.Property(x => x.UnitCostAtSale).HasPrecision(18, 4);
        builder.Property(x => x.LineReturnedCost).HasPrecision(18, 4);
        builder.Property(x => x.Reason).HasMaxLength(300);
        builder.Property(x => x.Notes).HasMaxLength(500);

        builder.HasOne(x => x.SalesReturn)
            .WithMany(r => r.Lines)
            .HasForeignKey(x => x.SalesReturnId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.SalesInvoiceLine)
            .WithMany()
            .HasForeignKey(x => x.SalesInvoiceLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Product)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ProductBatch)
            .WithMany()
            .HasForeignKey(x => x.ProductBatchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Unit)
            .WithMany()
            .HasForeignKey(x => x.UnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CustomerBalanceConfiguration : IEntityTypeConfiguration<CustomerBalance>
{
    public void Configure(EntityTypeBuilder<CustomerBalance> builder)
    {
        builder.ToTable("CustomerBalances");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReceivableBalance).HasPrecision(18, 4);
        builder.Property(x => x.RefundPayableBalance).HasPrecision(18, 4);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.CustomerId).IsUnique();

        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CustomerTransactionConfiguration : IEntityTypeConfiguration<CustomerTransaction>
{
    public void Configure(EntityTypeBuilder<CustomerTransaction> builder)
    {
        builder.ToTable("CustomerTransactions");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.ReceivableDelta).HasPrecision(18, 4);
        builder.Property(x => x.ReceivableBalanceAfter).HasPrecision(18, 4);
        builder.Property(x => x.RefundPayableDelta).HasPrecision(18, 4);
        builder.Property(x => x.RefundPayableBalanceAfter).HasPrecision(18, 4);
        builder.Property(x => x.ReferenceNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Username).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(500);

        builder.HasIndex(x => new { x.TransactionType, x.ReferenceId, x.IsReversal }).IsUnique();
        builder.HasIndex(x => new { x.CustomerId, x.TransactionDateUtc });

        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
