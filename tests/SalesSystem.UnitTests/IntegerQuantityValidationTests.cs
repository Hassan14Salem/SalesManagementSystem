using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Application.Modules.OpeningBalances;
using SalesSystem.Application.Modules.Purchasing;
using SalesSystem.Application.Modules.Sales;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Import;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class IntegerQuantityValidationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(100)]
    [InlineData(1000)]
    public void NormalizeToBaseUnit_WhenInteger_Succeeds(int quantity)
    {
        var product = new Product
        {
            Code = "P01",
            NameAr = "صنف",
            NameEn = "Product",
            BaseUnitId = 1
        };

        var normalized = product.NormalizeToBaseUnit(quantity, 1);
        Assert.Equal(quantity, normalized);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(2.25)]
    [InlineData(10.001)]
    public void NormalizeToBaseUnit_WhenFractional_ThrowsDomainException(decimal fractionalQty)
    {
        var product = new Product
        {
            Code = "P01",
            NameAr = "صنف",
            NameEn = "Product",
            BaseUnitId = 1
        };

        var ex = Assert.Throws<DomainException>(() => product.NormalizeToBaseUnit(fractionalQty, 1));
        Assert.Contains("whole number", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NormalizeToBaseUnit_WithAdditionalUnit_CalculatesAccurateIntegerBaseUnits()
    {
        var product = new Product
        {
            Code = "P01",
            NameAr = "صنف",
            NameEn = "Product",
            BaseUnitId = 1
        };
        // Box unit (Id 2) = 12 base units
        product.ProductUnits.Add(new ProductUnit
        {
            UnitId = 2,
            ConversionFactor = 12m,
            IsSalesUnit = true
        });

        // 3 boxes = 36 pieces
        var normalized = product.NormalizeToBaseUnit(3m, 2);
        Assert.Equal(36m, normalized);
    }

    [Fact]
    public void CreatePurchaseInvoiceValidator_RejectsFractionalQuantity()
    {
        var validator = new CreatePurchaseInvoiceRequestValidator();
        var request = new CreatePurchaseInvoiceRequest(
            SupplierId: 1,
            InvoiceNumber: "INV-100",
            InvoiceDate: new DateOnly(2026, 6, 1),
            WarehouseId: 1,
            HeaderDiscountAmount: 0m,
            TaxRateOverride: null,
            PaymentType: PurchasePaymentType.Cash,
            PaidAmount: 100m,
            PaymentMethod: PaymentMethod.Cash,
            PaymentAccountType: PaymentAccountType.MainCashTreasury,
            BankAccountName: null,
            PaymentReference: null,
            Notes: null,
            Lines:
            [
                new PurchaseInvoiceLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    UnitId: 1,
                    Quantity: 2.5m, // Fractional!
                    UnitPrice: 50m,
                    DiscountAmount: 0m,
                    Notes: null)
            ],
            Expenses: []);

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("whole number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreatePurchaseInvoiceValidator_AcceptsIntegerQuantity()
    {
        var validator = new CreatePurchaseInvoiceRequestValidator();
        var request = new CreatePurchaseInvoiceRequest(
            SupplierId: 1,
            InvoiceNumber: "INV-100",
            InvoiceDate: new DateOnly(2026, 6, 1),
            WarehouseId: 1,
            HeaderDiscountAmount: 0m,
            TaxRateOverride: null,
            PaymentType: PurchasePaymentType.Cash,
            PaidAmount: 100m,
            PaymentMethod: PaymentMethod.Cash,
            PaymentAccountType: PaymentAccountType.MainCashTreasury,
            BankAccountName: null,
            PaymentReference: null,
            Notes: null,
            Lines:
            [
                new PurchaseInvoiceLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    UnitId: 1,
                    Quantity: 2m, // Whole integer
                    UnitPrice: 50m,
                    DiscountAmount: 0m,
                    Notes: null)
            ],
            Expenses: []);

        var result = validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void CreateSalesInvoiceValidator_RejectsFractionalQuantity()
    {
        var validator = new CreateSalesInvoiceRequestValidator();
        var request = new CreateSalesInvoiceRequest(
            CustomerId: 1,
            SalesRepresentativeId: 1,
            WarehouseId: 1,
            InvoiceNumber: "SINV-100",
            InvoiceDate: new DateOnly(2026, 6, 1),
            HeaderDiscountType: DiscountType.Percentage,
            HeaderDiscountValue: 0m,
            TaxRateOverride: null,
            PaymentType: SalesPaymentType.Cash,
            PaidAmount: 100m,
            PaymentMethod: PaymentMethod.Cash,
            PaymentAccountType: PaymentAccountType.MainCashTreasury,
            BankAccountName: null,
            PaymentReference: null,
            Notes: null,
            Lines:
            [
                new SalesInvoiceLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    UnitId: 1,
                    Quantity: 3.75m, // Fractional!
                    UnitPrice: 50m,
                    DiscountType: DiscountType.Percentage,
                    DiscountValue: 0m,
                    Notes: null)
            ],
            Expenses: []);

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("whole number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreateSalesInvoiceValidator_AcceptsIntegerQuantity()
    {
        var validator = new CreateSalesInvoiceRequestValidator();
        var request = new CreateSalesInvoiceRequest(
            CustomerId: 1,
            SalesRepresentativeId: 1,
            WarehouseId: 1,
            InvoiceNumber: "SINV-100",
            InvoiceDate: new DateOnly(2026, 6, 1),
            HeaderDiscountType: DiscountType.Percentage,
            HeaderDiscountValue: 0m,
            TaxRateOverride: null,
            PaymentType: SalesPaymentType.Cash,
            PaidAmount: 150m,
            PaymentMethod: PaymentMethod.Cash,
            PaymentAccountType: PaymentAccountType.MainCashTreasury,
            BankAccountName: null,
            PaymentReference: null,
            Notes: null,
            Lines:
            [
                new SalesInvoiceLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    UnitId: 1,
                    Quantity: 3m, // Whole integer
                    UnitPrice: 50m,
                    DiscountType: DiscountType.Percentage,
                    DiscountValue: 0m,
                    Notes: null)
            ],
            Expenses: []);

        var result = validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void CreateInventoryDocumentValidator_RejectsFractionalQuantity()
    {
        var validator = new CreateInventoryDocumentValidator();
        var request = new CreateInventoryDocumentRequest(
            DocumentType: InventoryDocumentType.GoodsReceipt,
            DocumentNumber: null,
            DocumentDate: new DateOnly(2026, 6, 1),
            WarehouseId: 1,
            DestinationWarehouseId: null,
            Reason: null,
            Notes: null,
            Lines:
            [
                new InventoryDocumentLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    UnitId: 1,
                    Quantity: 1.2m, // Fractional!
                    UnitCost: 20m,
                    StockStatus: StockStatus.Available,
                    TargetStockStatus: null,
                    Reason: null,
                    Notes: null)
            ]);

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("whole number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InventoryOpeningBalancesValidator_RejectsFractionalQuantity()
    {
        var validator = new CreateInventoryOpeningBalanceValidator();
        var request = new CreateInventoryOpeningBalanceRequest(
            WarehouseId: 1,
            DocumentDate: new DateOnly(2026, 1, 1),
            DocumentNumber: "IOB-001",
            Notes: null,
            Lines:
            [
                new CreateInventoryOpeningBalanceLineRequest(
                    ProductId: 1,
                    ProductBatchId: null,
                    BatchNumber: null,
                    ExpiryDate: null,
                    UnitId: 1,
                    Quantity: 4.5m, // Fractional!
                    UnitCost: 10m,
                    StockStatus: StockStatus.Available,
                    Notes: null)
            ]);

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("whole number", StringComparison.OrdinalIgnoreCase));
    }
}
