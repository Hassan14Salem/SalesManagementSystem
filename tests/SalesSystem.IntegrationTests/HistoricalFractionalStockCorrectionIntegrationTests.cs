using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Application.Modules.Notifications;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Notifications;
using SalesSystem.Contracts.Reports;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.MasterData;
using SalesSystem.Domain.Entities.Sales;
using SalesSystem.Domain.Entities.Settings;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class HistoricalFractionalStockCorrectionIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record SeededIds(
        int Product1Id,
        int Product2Id,
        int Product3Id,
        int Warehouse1Id,
        int Warehouse2Id,
        int BaseUnitId,
        int SalesInvoiceId);

    private async Task<SeededIds> SeedHistoricalScenarioAsync(
        decimal wh2Prod1Qty = 12.0001m,
        decimal wh1Prod2Qty = 897.0001m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Ensure deterministic IDs 1 and 2 on isolated test DB tables (first run has last_value=NULL -> starts at 1; after Respawn RESEED 0 starts next row at 1)
        await db.Database.ExecuteSqlRawAsync("""
            IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID('dbo.Warehouses') AND last_value IS NOT NULL)
                DBCC CHECKIDENT ('dbo.Warehouses', RESEED, 0);
            IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID('dbo.Products') AND last_value IS NOT NULL)
                DBCC CHECKIDENT ('dbo.Products', RESEED, 0);
            IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID('dbo.InventoryDocuments') AND last_value IS NOT NULL)
                DBCC CHECKIDENT ('dbo.InventoryDocuments', RESEED, 0);
            """);

        var country = new Country { NameAr = "مصر", NameEn = "Egypt", IsActive = true };
        db.Countries.Add(country);
        await db.SaveChangesAsync();

        var city = new City { CountryId = country.Id, NameAr = "القاهرة", NameEn = "Cairo", IsActive = true };
        db.Cities.Add(city);
        await db.SaveChangesAsync();

        var area = new Area { CityId = city.Id, NameAr = "وسط", NameEn = "Central", IsActive = true };
        db.Areas.Add(area);

        var cat = new ProductCategory { NameAr = "مبيدات", NameEn = "Litters", IsActive = true };
        var unit = new Unit { NameAr = "زجاجة", NameEn = "bottle", IsActive = true };
        db.ProductCategories.Add(cat);
        db.Units.Add(unit);

        var rep = new SalesRepresentative { Code = "REP-01", NameAr = "رامي", NameEn = "Ramy", Phone = "0100000001", IsActive = true };
        db.SalesRepresentatives.Add(rep);
        await db.SaveChangesAsync();

        var wh1 = new Warehouse { Code = "01", NameAr = "مخزن العجيزي", NameEn = "Main Warehouse", Type = WarehouseType.Main, IsActive = true };
        var wh2 = new Warehouse { Code = "02", NameAr = "سيارة رامي", NameEn = "Ramy's Car", Type = WarehouseType.SubWarehouse, SalesRepresentativeId = rep.Id, IsActive = true };
        db.Warehouses.AddRange(wh1, wh2);
        await db.SaveChangesAsync();

        Assert.Equal(1, wh1.Id);
        Assert.Equal(2, wh2.Id);

        var prod1 = new Product { Code = "15987", NameAr = "جريت فيد كال بور", NameEn = "Great feed callboar", CategoryId = cat.Id, BaseUnitId = unit.Id, DefaultSellingPrice = 150m, IsActive = true };
        var prod2 = new Product { Code = "15988", NameAr = "ثيو موود", NameEn = "Thiomood", CategoryId = cat.Id, BaseUnitId = unit.Id, DefaultSellingPrice = 250m, IsActive = true };
        var prod3 = new Product { Code = "02369", NameAr = "صنف 3", NameEn = "Prod 3", CategoryId = cat.Id, BaseUnitId = unit.Id, DefaultSellingPrice = 500m, IsActive = true };
        db.Products.AddRange(prod1, prod2, prod3);
        await db.SaveChangesAsync();

        var customer = new Customer { Code = "C-01", NameAr = "عميل 1", NameEn = "Customer 1", AreaId = area.Id, SalesRepresentativeId = rep.Id, IsActive = true };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();

        var historicalDate = new DateTimeOffset(2026, 11, 15, 9, 45, 0, TimeSpan.Zero);

        var grn1 = new InventoryDocument
        {
            DocumentType = InventoryDocumentType.GoodsReceipt,
            DocumentNumber = "GRN-2026-000001",
            DocumentDate = new DateOnly(2026, 11, 15),
            Status = DocumentStatus.Approved,
            WarehouseId = wh1.Id,
            ApprovedAtUtc = historicalDate,
            ApprovedBy = "admin",
            Lines =
            [
                new InventoryDocumentLine { ProductId = prod1.Id, UnitId = unit.Id, Quantity = 100.0001m, BaseQuantity = 100.0001m, UnitCost = 50m, LineTotal = 5000.0050m, StockStatus = StockStatus.Available },
                new InventoryDocumentLine { ProductId = prod2.Id, UnitId = unit.Id, Quantity = 100.0001m, BaseQuantity = 100.0001m, UnitCost = 40m, LineTotal = 4000.0040m, StockStatus = StockStatus.Available }
            ]
        };
        var trn1 = new InventoryDocument
        {
            DocumentType = InventoryDocumentType.WarehouseTransfer,
            DocumentNumber = "TRN-2026-000001",
            DocumentDate = new DateOnly(2026, 11, 15),
            Status = DocumentStatus.Approved,
            WarehouseId = wh1.Id,
            DestinationWarehouseId = wh2.Id,
            TransferDirection = TransferDirection.MainToSub,
            ApprovedAtUtc = historicalDate.AddSeconds(6),
            ApprovedBy = "admin",
            Lines =
            [
                new InventoryDocumentLine { ProductId = prod1.Id, UnitId = unit.Id, Quantity = 50.0001m, BaseQuantity = 50.0001m, UnitCost = 50m, LineTotal = 2500.0050m, StockStatus = StockStatus.Available }
            ]
        };
        db.InventoryDocuments.AddRange(grn1, trn1);
        await db.SaveChangesAsync();

        var prod1Total = 82.0000m + wh2Prod1Qty;
        var prod2Total = wh1Prod2Qty + 42.0000m;

        db.StockBalances.AddRange(
            new StockBalance { WarehouseId = wh1.Id, ProductId = prod1.Id, StockStatus = StockStatus.Available, QuantityOnHand = 82.0000m },
            new StockBalance { WarehouseId = wh2.Id, ProductId = prod1.Id, StockStatus = StockStatus.Available, QuantityOnHand = wh2Prod1Qty },
            new StockBalance { WarehouseId = wh1.Id, ProductId = prod2.Id, StockStatus = StockStatus.Available, QuantityOnHand = wh1Prod2Qty },
            new StockBalance { WarehouseId = wh2.Id, ProductId = prod2.Id, StockStatus = StockStatus.Available, QuantityOnHand = 42.0000m },
            new StockBalance { WarehouseId = wh1.Id, ProductId = prod3.Id, StockStatus = StockStatus.Available, QuantityOnHand = 497.0000m },
            new StockBalance { WarehouseId = wh2.Id, ProductId = prod3.Id, StockStatus = StockStatus.Available, QuantityOnHand = 29.0000m }
        );

        db.ProductCosts.AddRange(
            new ProductCost { ProductId = prod1.Id, TotalQuantityOnHand = prod1Total, AverageCost = 115.2380m },
            new ProductCost { ProductId = prod2.Id, TotalQuantityOnHand = prod2Total, AverageCost = 187.7273m },
            new ProductCost { ProductId = prod3.Id, TotalQuantityOnHand = 526.0000m, AverageCost = 440.4959m }
        );

        db.WarehouseProductCosts.AddRange(
            new WarehouseProductCost { WarehouseId = wh1.Id, ProductId = prod1.Id, TotalQuantityOnHand = 82.0000m, AverageCost = 115.2380m },
            new WarehouseProductCost { WarehouseId = wh2.Id, ProductId = prod1.Id, TotalQuantityOnHand = wh2Prod1Qty, AverageCost = 115.2380m },
            new WarehouseProductCost { WarehouseId = wh1.Id, ProductId = prod2.Id, TotalQuantityOnHand = wh1Prod2Qty, AverageCost = 187.7273m },
            new WarehouseProductCost { WarehouseId = wh2.Id, ProductId = prod2.Id, TotalQuantityOnHand = 42.0000m, AverageCost = 187.7273m },
            new WarehouseProductCost { WarehouseId = wh1.Id, ProductId = prod3.Id, TotalQuantityOnHand = 497.0000m, AverageCost = 440.4959m },
            new WarehouseProductCost { WarehouseId = wh2.Id, ProductId = prod3.Id, TotalQuantityOnHand = 29.0000m, AverageCost = 440.4959m }
        );

        // Minimal ledger history tying out current balances for Prod 1 (Wh1=82, Wh2=12.0001) & Prod 2 (Wh1=897.0001, Wh2=42)
        db.StockTransactions.AddRange(
            new StockTransaction { WarehouseId = wh1.Id, ProductId = prod1.Id, UnitId = unit.Id, Quantity = 100.0001m, BaseQuantity = 100.0001m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 50m, TotalCost = 5000.0050m, BalanceAfter = 100.0001m, ReferenceType = StockReferenceType.GoodsReceipt, ReferenceId = grn1.Id, ReferenceLineId = 1, ReferenceNumber = grn1.DocumentNumber, TransactionDateUtc = historicalDate, Username = "admin" },
            new StockTransaction { WarehouseId = wh1.Id, ProductId = prod1.Id, UnitId = unit.Id, Quantity = 50.0001m, BaseQuantity = 50.0001m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Outbound, UnitCost = 50m, TotalCost = 2500.0050m, BalanceAfter = 50.0000m, ReferenceType = StockReferenceType.WarehouseTransfer, ReferenceId = trn1.Id, ReferenceLineId = 1, ReferenceNumber = trn1.DocumentNumber, TransactionDateUtc = historicalDate.AddSeconds(6), Username = "admin" },
            new StockTransaction { WarehouseId = wh2.Id, ProductId = prod1.Id, UnitId = unit.Id, Quantity = 50.0001m, BaseQuantity = 50.0001m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 50m, TotalCost = 2500.0050m, BalanceAfter = 50.0001m, ReferenceType = StockReferenceType.WarehouseTransfer, ReferenceId = trn1.Id, ReferenceLineId = 1, ReferenceNumber = trn1.DocumentNumber, TransactionDateUtc = historicalDate.AddSeconds(6), Username = "admin" },
            new StockTransaction { WarehouseId = wh1.Id, ProductId = prod1.Id, UnitId = unit.Id, Quantity = 32.0000m, BaseQuantity = 32.0000m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 120m, TotalCost = 3840m, BalanceAfter = 82.0000m, ReferenceType = StockReferenceType.PurchaseInvoice, ReferenceId = 10, ReferenceLineId = 1, ReferenceNumber = "PUR-SEED-1", TransactionDateUtc = historicalDate.AddDays(1), Username = "admin" },
            new StockTransaction { WarehouseId = wh2.Id, ProductId = prod1.Id, UnitId = unit.Id, Quantity = 50.0001m - wh2Prod1Qty, BaseQuantity = 50.0001m - wh2Prod1Qty, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Outbound, UnitCost = 115.2380m, TotalCost = 4379.0440m, BalanceAfter = wh2Prod1Qty, ReferenceType = StockReferenceType.SalesInvoice, ReferenceId = 1, ReferenceLineId = 1, ReferenceNumber = "INV-SEED-1", TransactionDateUtc = historicalDate.AddDays(2), Username = "admin" },

            new StockTransaction { WarehouseId = wh1.Id, ProductId = prod2.Id, UnitId = unit.Id, Quantity = 100.0001m, BaseQuantity = 100.0001m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 40m, TotalCost = 4000.0040m, BalanceAfter = 100.0001m, ReferenceType = StockReferenceType.GoodsReceipt, ReferenceId = grn1.Id, ReferenceLineId = 2, ReferenceNumber = grn1.DocumentNumber, TransactionDateUtc = historicalDate, Username = "admin" },
            new StockTransaction { WarehouseId = wh1.Id, ProductId = prod2.Id, UnitId = unit.Id, Quantity = wh1Prod2Qty - 100.0001m, BaseQuantity = wh1Prod2Qty - 100.0001m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 202.5m, TotalCost = 161392.5m, BalanceAfter = wh1Prod2Qty, ReferenceType = StockReferenceType.PurchaseInvoice, ReferenceId = 1, ReferenceLineId = 1, ReferenceNumber = "PUR-SEED-2", TransactionDateUtc = historicalDate.AddHours(1), Username = "admin" },
            new StockTransaction { WarehouseId = wh2.Id, ProductId = prod2.Id, UnitId = unit.Id, Quantity = 42.0000m, BaseQuantity = 42.0000m, StockStatus = StockStatus.Available, Direction = StockMovementDirection.Inbound, UnitCost = 187.7273m, TotalCost = 7884.5466m, BalanceAfter = 42.0000m, ReferenceType = StockReferenceType.WarehouseTransfer, ReferenceId = 9, ReferenceLineId = 2, ReferenceNumber = "TRN-SEED-2", TransactionDateUtc = historicalDate.AddDays(1), Username = "admin" }
        );

        var inv = new SalesInvoice
        {
            InvoiceNumber = "INV-HIST-1",
            InvoiceDate = new DateOnly(2026, 11, 20),
            Status = DocumentStatus.Approved,
            CustomerId = customer.Id,
            SalesRepresentativeId = rep.Id,
            WarehouseId = wh2.Id,
            PaymentType = SalesPaymentType.Cash,
            GoodsSubtotal = 150m,
            NetGoodsTotal = 150m,
            GrandTotal = 150m,
            PaidAmount = 150m,
            RemainingAmount = 0m,
            TotalCostOfGoodsSold = 115.2380m,
            NetHistoricalProfit = 34.7620m,
            Lines =
            [
                new SalesInvoiceLine
                {
                    ProductId = prod1.Id,
                    UnitId = unit.Id,
                    Quantity = 1m,
                    BaseQuantity = 1m,
                    UnitPrice = 150m,
                    LineNetAmount = 150m,
                    EffectiveNetAmount = 150m,
                    UnitCostAtSale = 115.2380m,
                    TotalCostAtSale = 115.2380m,
                    LineProfitAtSale = 34.7620m
                }
            ]
        };
        db.SalesInvoices.Add(inv);
        await db.SaveChangesAsync();

        return new SeededIds(prod1.Id, prod2.Id, prod3.Id, wh1.Id, wh2.Id, unit.Id, inv.Id);
    }

    [Fact]
    public async Task ExecuteAsync_CorrectsBothWhitelistedBalances_SynchronizesAllTables_PreservesHistoryAndUpdatesReports()
    {
        var ids = await SeedHistoricalScenarioAsync();
        var adminClient = await factory.CreateAuthenticatedClientAsync();

        // 1. Pre-correction exports expose 12.0001, 897.0001, and 1,559.0002
        var preXlResp = await adminClient.GetAsync("api/v1/reports/inventory/export/excel");
        preXlResp.EnsureSuccessStatusCode();
        using (var preMs = new MemoryStream(await preXlResp.Content.ReadAsByteArrayAsync()))
        using (var preWb = new XLWorkbook(preMs))
        {
            var ws = preWb.Worksheet(1);
            Assert.Equal("1,559.0002", ws.Cell(6, 2).GetFormattedString());
        }

        // 2. Normal fractional GoodsIssue (0.0001) remains rejected by API validation
        var fracReq = await adminClient.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, new DateOnly(2026, 12, 16), ids.Warehouse2Id, null, "Attempt fractional", null,
            [new InventoryDocumentLineRequest(ids.Product1Id, null, ids.BaseUnitId, 0.0001m, 0m, StockStatus.Available, null, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, fracReq.StatusCode);

        // 3. Execute internal remediation operation via scoped service (isolated test DB)
        using (var scope = factory.Services.CreateScope())
        {
            var svc = CreateCorrectionServiceWithUser(scope.ServiceProvider, new TestUserContext(
                userId: 1, username: "admin", isAuth: true, isAdmin: true, canAllWh: true,
                [Permissions.SystemAdmin.SettingsManage, Permissions.Inventory.Approve]));

            var result = await svc.ExecuteAsync("DEFECT-08 approved historical fractional balance cleanup");
            Assert.True(result.IsSuccess, result.Error?.Message);

            var data = result.Value!;
            Assert.Equal(2, data.CorrectedItems.Count);
            Assert.Equal(-0.0303m, data.TotalValuationDelta);

            var item1 = data.CorrectedItems.Single(x => x.ProductCode == "15987");
            Assert.Equal(12.0001m, item1.QuantityBefore);
            Assert.Equal(12.0000m, item1.QuantityAfter);
            Assert.Equal(0.0001m, item1.RemainderRemoved);
            Assert.Equal(115.2380m, item1.UnchangedAverageCost);
            Assert.Equal(-0.0115m, item1.ValuationDelta);

            var item2 = data.CorrectedItems.Single(x => x.ProductCode == "15988");
            Assert.Equal(897.0001m, item2.QuantityBefore);
            Assert.Equal(897.0000m, item2.QuantityAfter);
            Assert.Equal(0.0001m, item2.RemainderRemoved);
            Assert.Equal(187.7273m, item2.UnchangedAverageCost);
            Assert.Equal(-0.0188m, item2.ValuationDelta);

            // 4. Second execution must be safely rejected
            var secondRun = await svc.ExecuteAsync("Retry");
            Assert.True(secondRun.IsFailure);
            Assert.Equal(ErrorType.Conflict, secondRun.Error!.Type);
            Assert.Equal("Correction.AlreadyExecuted", secondRun.Error.Code);
        }

        // 5. Post-correction reconciliation in isolated DB
        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

            var balances = await db.StockBalances.AsNoTracking().ToListAsync();
            Assert.All(balances, b => Assert.Equal(b.QuantityOnHand, decimal.Truncate(b.QuantityOnHand)));

            var bProd1Wh2 = balances.Single(b => b.ProductId == ids.Product1Id && b.WarehouseId == ids.Warehouse2Id);
            var bProd2Wh1 = balances.Single(b => b.ProductId == ids.Product2Id && b.WarehouseId == ids.Warehouse1Id);
            Assert.Equal(12.0000m, bProd1Wh2.QuantityOnHand);
            Assert.Equal(897.0000m, bProd2Wh1.QuantityOnHand);

            // WarehouseProductCosts & ProductCosts synchronization & unchanged AverageCost
            var whCost12 = await db.WarehouseProductCosts.SingleAsync(c => c.WarehouseId == ids.Warehouse2Id && c.ProductId == ids.Product1Id);
            var whCost21 = await db.WarehouseProductCosts.SingleAsync(c => c.WarehouseId == ids.Warehouse1Id && c.ProductId == ids.Product2Id);
            Assert.Equal(12.0000m, whCost12.TotalQuantityOnHand);
            Assert.Equal(115.2380m, whCost12.AverageCost);
            Assert.Equal(897.0000m, whCost21.TotalQuantityOnHand);
            Assert.Equal(187.7273m, whCost21.AverageCost);

            var pc1 = await db.ProductCosts.SingleAsync(c => c.ProductId == ids.Product1Id);
            var pc2 = await db.ProductCosts.SingleAsync(c => c.ProductId == ids.Product2Id);
            Assert.Equal(94.0000m, pc1.TotalQuantityOnHand);
            Assert.Equal(115.2380m, pc1.AverageCost);
            Assert.Equal(939.0000m, pc2.TotalQuantityOnHand);
            Assert.Equal(187.7273m, pc2.AverageCost);

            // StockTransactions ledger continuity
            var corrTxs = await db.StockTransactions.AsNoTracking()
                .Where(t => t.ReferenceType == StockReferenceType.FractionalRemainderCorrection)
                .OrderBy(t => t.ReferenceLineId)
                .ToListAsync();
            Assert.Equal(2, corrTxs.Count);
            Assert.Equal(StockMovementDirection.Outbound, corrTxs[0].Direction);
            Assert.Equal(0.0001m, corrTxs[0].BaseQuantity);
            Assert.Equal(115.2380m, corrTxs[0].UnitCost);
            Assert.Equal(0.0115m, corrTxs[0].TotalCost);
            Assert.Equal(12.0000m, corrTxs[0].BalanceAfter);

            Assert.Equal(StockMovementDirection.Outbound, corrTxs[1].Direction);
            Assert.Equal(0.0001m, corrTxs[1].BaseQuantity);
            Assert.Equal(187.7273m, corrTxs[1].UnitCost);
            Assert.Equal(0.0188m, corrTxs[1].TotalCost);
            Assert.Equal(897.0000m, corrTxs[1].BalanceAfter);

            var sumProd1Wh2 = await db.StockTransactions.Where(t => t.ProductId == ids.Product1Id && t.WarehouseId == ids.Warehouse2Id)
                .SumAsync(t => t.Direction == StockMovementDirection.Inbound ? t.BaseQuantity : -t.BaseQuantity);
            var sumProd2Wh1 = await db.StockTransactions.Where(t => t.ProductId == ids.Product2Id && t.WarehouseId == ids.Warehouse1Id)
                .SumAsync(t => t.Direction == StockMovementDirection.Inbound ? t.BaseQuantity : -t.BaseQuantity);
            Assert.Equal(12.0000m, sumProd1Wh2);
            Assert.Equal(897.0000m, sumProd2Wh1);

            // AuditLogs completeness
            var auditEntries = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Action == "FractionalStockCorrection")
                .OrderBy(a => a.Id)
                .ToListAsync();
            Assert.Equal(2, auditEntries.Count);
            Assert.All(auditEntries, a =>
            {
                Assert.Equal(nameof(StockBalance), a.EntityName);
                Assert.Equal("admin", a.Username);
                Assert.NotNull(a.OldValuesJson);
                Assert.NotNull(a.NewValuesJson);
                using var newDoc = JsonDocument.Parse(a.NewValuesJson!);
                Assert.Equal("DEFECT-08 approved historical fractional balance cleanup", newDoc.RootElement.GetProperty("Reason").GetString());
                Assert.True(newDoc.RootElement.TryGetProperty("SourceDocumentReference", out _));
            });

            // Zero financial vouchers or financial transactions created; historical COGS & documents intact
            Assert.Equal(0, await db.FinancialVouchers.CountAsync());
            Assert.Equal(0, await db.FinancialTransactions.CountAsync());

            var grn = await db.InventoryDocuments.Include(d => d.Lines).SingleAsync(d => d.DocumentNumber == "GRN-2026-000001");
            Assert.Equal(100.0001m, grn.Lines.First(l => l.ProductId == ids.Product1Id).BaseQuantity);
            var histInv = await db.SalesInvoices.SingleAsync(i => i.Id == ids.SalesInvoiceId);
            Assert.Equal(115.2380m, histInv.TotalCostOfGoodsSold);
        }

        // 6. Post-correction report & exports show exact whole numbers
        var postInvRep = await adminClient.GetFromJsonAsync<InventoryReportDto>("api/v1/reports/inventory");
        Assert.Equal(1559.0000m, postInvRep!.Summary.TotalAvailableQuantity);

        var postXlResp = await adminClient.GetAsync("api/v1/reports/inventory/export/excel");
        postXlResp.EnsureSuccessStatusCode();
        using (var postMs = new MemoryStream(await postXlResp.Content.ReadAsByteArrayAsync()))
        using (var postWb = new XLWorkbook(postMs))
        {
            var ws = postWb.Worksheet(1);
            Assert.Equal("1,559", ws.Cell(6, 2).GetFormattedString());
        }

        var postPdfResp = await adminClient.GetAsync("api/v1/reports/inventory/export/pdf?lang=en");
        postPdfResp.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", postPdfResp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ExecuteAsync_WhenSecondTargetHasUnexpectedBalance_RollsBackEntireTransaction()
    {
        var ids = await SeedHistoricalScenarioAsync(wh2Prod1Qty: 12.0001m, wh1Prod2Qty: 897.0005m);

        using var scope = factory.Services.CreateScope();
        var svc = CreateCorrectionServiceWithUser(scope.ServiceProvider, new TestUserContext(
            1, "admin", true, true, true, []));

        var res = await svc.ExecuteAsync("Should fail atomically on target 2");
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.BusinessRule, res.Error!.Type);
        Assert.Equal("Correction.UnexpectedBalance", res.Error.Code);

        // First target (15987 / Wh 2) MUST remain 12.0001 (rolled back / untouched)
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bal1 = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product1Id && b.WarehouseId == ids.Warehouse2Id);
        var bal2 = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product2Id && b.WarehouseId == ids.Warehouse1Id);
        Assert.Equal(12.0001m, bal1.QuantityOnHand);
        Assert.Equal(897.0005m, bal2.QuantityOnHand);
        Assert.Equal(0, await db.StockTransactions.CountAsync(t => t.ReferenceType == StockReferenceType.FractionalRemainderCorrection));
        Assert.Equal(0, await db.AuditLogs.CountAsync(a => a.Action == "FractionalStockCorrection"));
    }

    [Fact]
    public async Task ExecuteAsync_WhenAuditLoggingFailsMidTransaction_RollsBackStockBalancesAndTransactions()
    {
        var ids = await SeedHistoricalScenarioAsync();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dt = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var adminUser = new TestUserContext(1, "admin", true, true, true, []);
        var failingAudit = new FailingAuditLogger();

        var svc = new HistoricalFractionalStockCorrectionService(
            db, adminUser, dt, failingAudit, NullLogger<HistoricalFractionalStockCorrectionService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteAsync("Simulate audit failure"));

        // Verify full SQL transaction rollback using fresh scope
        using var verifyScope = factory.Services.CreateScope();
        var freshDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var b1 = await freshDb.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product1Id && b.WarehouseId == ids.Warehouse2Id);
        var b2 = await freshDb.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product2Id && b.WarehouseId == ids.Warehouse1Id);
        Assert.Equal(12.0001m, b1.QuantityOnHand);
        Assert.Equal(897.0001m, b2.QuantityOnHand);
        Assert.Equal(0, await freshDb.StockTransactions.CountAsync(t => t.ReferenceType == StockReferenceType.FractionalRemainderCorrection));
    }

    [Fact]
    public async Task ExecuteAsync_EnforcesAuthorizationBoundary()
    {
        await SeedHistoricalScenarioAsync();

        using var scope = factory.Services.CreateScope();

        var anonSvc = CreateCorrectionServiceWithUser(scope.ServiceProvider, new TestUserContext(
            null, null, isAuth: false, isAdmin: false, canAllWh: false, []));
        var anonRes = await anonSvc.ExecuteAsync("Unauthorized attempt");
        Assert.True(anonRes.IsFailure);
        Assert.Equal(ErrorType.Unauthorized, anonRes.Error!.Type);

        var partialPermSvc = CreateCorrectionServiceWithUser(scope.ServiceProvider, new TestUserContext(
            5, "clerk", isAuth: true, isAdmin: false, canAllWh: true, [Permissions.Inventory.Approve]));
        var forbiddenRes = await partialPermSvc.ExecuteAsync("Missing SystemAdmin permission");
        Assert.True(forbiddenRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, forbiddenRes.Error!.Type);

        var restrictedWhSvc = CreateCorrectionServiceWithUser(scope.ServiceProvider, new TestUserContext(
            6, "wh-user", isAuth: true, isAdmin: false, canAllWh: false,
            [Permissions.SystemAdmin.SettingsManage, Permissions.Inventory.Approve]));
        var whForbiddenRes = await restrictedWhSvc.ExecuteAsync("Missing all-warehouse scope");
        Assert.True(whForbiddenRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, whForbiddenRes.Error!.Type);
    }

    [Fact]
    public async Task ExecuteAsync_WhenConcurrentModificationOccurs_ReturnsConcurrencyConflictAndLeavesAllTablesConsistent()
    {
        var ids = await SeedHistoricalScenarioAsync();

        // Build an isolated DbContext with a SaveChangesInterceptor that modifies StockBalance ID=3 on a separate connection
        // right before EF Core commits, forcing a genuine SQL Server RowVersion DbUpdateConcurrencyException.
        var interceptor = new ConcurrentStockBalanceBumpInterceptor(factory.ConnectionString, ids.Warehouse2Id, ids.Product1Id);
        using (var scope = factory.Services.CreateScope())
        {
            var dt = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            var adminUser = new TestUserContext(1, "admin", true, true, true, []);
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(factory.ConnectionString)
                .AddInterceptors(interceptor)
                .Options;

            await using var concurrentDb = new AppDbContext(options, adminUser, dt);
            var svc = new HistoricalFractionalStockCorrectionService(
                concurrentDb,
                adminUser,
                dt,
                new ExplicitUserAuditLogger(concurrentDb, adminUser, dt),
                NullLogger<HistoricalFractionalStockCorrectionService>.Instance);

            var conflictRes = await svc.ExecuteAsync("Should detect concurrent RowVersion conflict");
            Assert.True(interceptor.Triggered);
            Assert.True(conflictRes.IsFailure);
            Assert.Equal("Concurrency.Conflict", conflictRes.Error!.Code);
            Assert.Equal(ErrorType.Conflict, conflictRes.Error.Type);
        }

        // Verify zero partial persistence across all tables
        using (var verifyScope = factory.Services.CreateScope())
        {
            var freshDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var b1 = await freshDb.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product1Id && b.WarehouseId == ids.Warehouse2Id);
            var b2 = await freshDb.StockBalances.AsNoTracking().SingleAsync(b => b.ProductId == ids.Product2Id && b.WarehouseId == ids.Warehouse1Id);
            Assert.Equal(12.0001m, b1.QuantityOnHand);
            Assert.Equal(897.0001m, b2.QuantityOnHand);

            var whCost1 = await freshDb.WarehouseProductCosts.AsNoTracking().SingleAsync(c => c.WarehouseId == ids.Warehouse2Id && c.ProductId == ids.Product1Id);
            var whCost2 = await freshDb.WarehouseProductCosts.AsNoTracking().SingleAsync(c => c.WarehouseId == ids.Warehouse1Id && c.ProductId == ids.Product2Id);
            Assert.Equal(12.0001m, whCost1.TotalQuantityOnHand);
            Assert.Equal(115.2380m, whCost1.AverageCost);
            Assert.Equal(897.0001m, whCost2.TotalQuantityOnHand);
            Assert.Equal(187.7273m, whCost2.AverageCost);

            var pc1 = await freshDb.ProductCosts.AsNoTracking().SingleAsync(c => c.ProductId == ids.Product1Id);
            var pc2 = await freshDb.ProductCosts.AsNoTracking().SingleAsync(c => c.ProductId == ids.Product2Id);
            Assert.Equal(94.0001m, pc1.TotalQuantityOnHand);
            Assert.Equal(939.0001m, pc2.TotalQuantityOnHand);

            Assert.Equal(0, await freshDb.StockTransactions.CountAsync(t => t.ReferenceType == StockReferenceType.FractionalRemainderCorrection));
            Assert.Equal(0, await freshDb.AuditLogs.CountAsync(a => a.Action == "FractionalStockCorrection"));
        }

        // Subsequent clean execution succeeds and subsequent replay is rejected as AlreadyExecuted
        using (var retryScope = factory.Services.CreateScope())
        {
            var svc = CreateCorrectionServiceWithUser(retryScope.ServiceProvider, new TestUserContext(
                1, "admin", true, true, true, [Permissions.SystemAdmin.SettingsManage, Permissions.Inventory.Approve]));

            var retryRes = await svc.ExecuteAsync("Clean retry after concurrency conflict");
            Assert.True(retryRes.IsSuccess, retryRes.Error?.Message);
            Assert.Equal(-0.0303m, retryRes.Value!.TotalValuationDelta);

            var replayRes = await svc.ExecuteAsync("Should fail idempotently");
            Assert.True(replayRes.IsFailure);
            Assert.Equal("Correction.AlreadyExecuted", replayRes.Error!.Code);
            Assert.Equal(ErrorType.Conflict, replayRes.Error.Type);
        }
    }

    [Fact]
    public async Task GenerateNotificationsAsync_LowStockMessages_PreserveFractionalQuantityAndOmitTrailingZeros()
    {
        var ids = await SeedHistoricalScenarioAsync();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var settings = await db.SystemSettings.FirstAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue);
        settings.EnableMinimumStockAlerts = true;
        settings.DefaultMinimumStockThreshold = 20m;
        settings.NotifyStockBelowMinimum = true;
        await db.SaveChangesAsync();

        var notifSvc = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var genRes = await notifSvc.GenerateNotificationsAsync();
        Assert.True(genRes.IsSuccess, genRes.Error?.Message);

        var lowNotif = await db.Notifications.AsNoTracking()
            .Where(n => n.Type == SalesSystem.Domain.Entities.Notifications.NotificationType.StockBelowMinimum
                        && n.ReferenceNumber == "15987"
                        && n.WarehouseId == ids.Warehouse2Id)
            .FirstOrDefaultAsync();

        Assert.NotNull(lowNotif);
        Assert.Contains("(12.0001)", lowNotif!.DescriptionAr);
        Assert.Contains("(20)", lowNotif.DescriptionAr);
        Assert.Contains("(12.0001)", lowNotif.DescriptionEn);
        Assert.Contains("(20)", lowNotif.DescriptionEn);
        Assert.DoesNotContain("20.00", lowNotif.DescriptionEn);
    }

    private sealed class ConcurrentStockBalanceBumpInterceptor(
        string connectionString,
        int warehouseId,
        int productId) : SaveChangesInterceptor
    {
        public bool Triggered { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Triggered && eventData.Context is not null &&
                eventData.Context.ChangeTracker.Entries<StockBalance>().Any(e => e.State == EntityState.Modified))
            {
                Triggered = true;
                await using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync(cancellationToken);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.StockBalances SET QuantityOnHand = QuantityOnHand WHERE WarehouseId = @w AND ProductId = @p AND ProductBatchId IS NULL;";
                cmd.Parameters.AddWithValue("@w", warehouseId);
                cmd.Parameters.AddWithValue("@p", productId);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static HistoricalFractionalStockCorrectionService CreateCorrectionServiceWithUser(
        IServiceProvider sp,
        ICurrentUserService user) => new(
            sp.GetRequiredService<AppDbContext>(),
            user,
            sp.GetRequiredService<IDateTimeProvider>(),
            new ExplicitUserAuditLogger(sp.GetRequiredService<AppDbContext>(), user, sp.GetRequiredService<IDateTimeProvider>()),
            NullLogger<HistoricalFractionalStockCorrectionService>.Instance);

    private sealed class TestUserContext(
        int? userId,
        string? username,
        bool isAuth,
        bool isAdmin,
        bool canAllWh,
        IEnumerable<string> permissions) : ICurrentUserService
    {
        private readonly HashSet<string> _perms = new(permissions, StringComparer.OrdinalIgnoreCase);
        public int? UserId => userId;
        public string? Username => username;
        public string? Role => isAdmin ? "Admin" : "User";
        public string? CorrelationId => "test-d08";
        public bool IsAuthenticated => isAuth;
        public bool IsAdmin => isAdmin;
        public bool CanAccessAllWarehouses => canAllWh;
        public bool HasPermission(string permissionCode) => _perms.Contains(permissionCode);
        public bool CanAccessWarehouse(int warehouseId) => canAllWh;
        public IReadOnlyCollection<int> AllowedWarehouseIds => Array.Empty<int>();
    }

    private sealed class ExplicitUserAuditLogger(
        IApplicationDbContext db,
        ICurrentUserService user,
        IDateTimeProvider dt) : IAuditLogger
    {
        public async Task LogAsync(string action, string entityName, string entityId, object? oldValues, object? newValues, CancellationToken ct = default)
        {
            db.AuditLogs.Add(new SalesSystem.Domain.Entities.Security.AuditLog
            {
                UserId = user.UserId,
                Username = user.Username ?? "System",
                Action = action,
                EntityName = entityName,
                EntityId = entityId,
                OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
                NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues),
                CorrelationId = user.CorrelationId,
                TimestampUtc = dt.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private sealed class FailingAuditLogger : IAuditLogger
    {
        public Task LogAsync(string action, string entityName, string entityId, object? oldValues, object? newValues, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated audit log failure for rollback verification.");
    }
}
