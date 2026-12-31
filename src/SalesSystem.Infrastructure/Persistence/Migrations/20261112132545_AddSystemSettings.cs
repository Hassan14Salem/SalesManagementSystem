using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SystemSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SingletonKey = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CompanyNameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CompanyNameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LogoBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    LogoContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CompanyAddressAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CompanyAddressEn = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PrimaryPhone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SecondaryPhone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Website = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TaxRegistrationNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CurrencyCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    CurrencyNameAr = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CurrencyNameEn = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CurrencySymbol = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    CurrencyDecimalPlaces = table.Column<int>(type: "int", nullable: false),
                    CurrencySymbolPosition = table.Column<int>(type: "int", nullable: false),
                    FinancialYearMode = table.Column<int>(type: "int", nullable: false),
                    FinancialYearStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FinancialYearEndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsTaxEnabled = table.Column<bool>(type: "bit", nullable: false),
                    DefaultTaxRate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    PricesIncludeTax = table.Column<bool>(type: "bit", nullable: false),
                    DefaultLanguage = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DateFormat = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NumberFormatMode = table.Column<int>(type: "int", nullable: false),
                    DocumentOutputLanguage = table.Column<int>(type: "int", nullable: false),
                    DefaultPageSize = table.Column<int>(type: "int", nullable: false),
                    CompactTables = table.Column<bool>(type: "bit", nullable: false),
                    ShowDashboardSummary = table.Column<bool>(type: "bit", nullable: false),
                    SalesInvoicePrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PurchaseInvoicePrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SalesReturnPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PurchaseReturnPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    InventoryTransferPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReceiptPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PaymentPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DocumentSequenceDigits = table.Column<int>(type: "int", nullable: false),
                    IncludeYearInDocumentNumber = table.Column<bool>(type: "bit", nullable: false),
                    ShowCompanyLogoOnInvoices = table.Column<bool>(type: "bit", nullable: false),
                    ShowCompanyAddressOnInvoices = table.Column<bool>(type: "bit", nullable: false),
                    ShowCompanyPhoneOnInvoices = table.Column<bool>(type: "bit", nullable: false),
                    ShowTaxNumberOnInvoices = table.Column<bool>(type: "bit", nullable: false),
                    ShowBatchAndExpiryOnInvoices = table.Column<bool>(type: "bit", nullable: false),
                    InvoicePaperSize = table.Column<int>(type: "int", nullable: false),
                    InvoiceHeaderTextAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InvoiceHeaderTextEn = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InvoiceFooterTextAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InvoiceFooterTextEn = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AllowNegativeStock = table.Column<bool>(type: "bit", nullable: false),
                    EnableMinimumStockAlerts = table.Column<bool>(type: "bit", nullable: false),
                    DefaultMinimumStockThreshold = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EnableExpiryNotifications = table.Column<bool>(type: "bit", nullable: false),
                    ExpiryWarningDays = table.Column<int>(type: "int", nullable: false),
                    ExpiryPolicy = table.Column<int>(type: "int", nullable: false),
                    NotifyLowStock = table.Column<bool>(type: "bit", nullable: false),
                    NotifyNearExpiry = table.Column<bool>(type: "bit", nullable: false),
                    NotifyOverdueCustomerBalance = table.Column<bool>(type: "bit", nullable: false),
                    NotifyOverdueSupplierPayable = table.Column<bool>(type: "bit", nullable: false),
                    NotifyPendingApprovals = table.Column<bool>(type: "bit", nullable: false),
                    NearExpiryReminderDays = table.Column<int>(type: "int", nullable: false),
                    OverdueBalanceReminderDays = table.Column<int>(type: "int", nullable: false),
                    NotificationRefreshMinutes = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemSettings", x => x.Id);
                    table.CheckConstraint("CK_SystemSettings_Singleton", "[SingletonKey] = 'SYSTEM'");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SystemSettings_SingletonKey",
                table: "SystemSettings",
                column: "SingletonKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SystemSettings");
        }
    }
}
