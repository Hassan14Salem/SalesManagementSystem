using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Expenses;

namespace SalesSystem.Application.Modules.Expenses;

public interface IExpenseService
{
    Task<Result<PagedResult<ExpenseDto>>> GetPagedAsync(ExpenseFilterRequest request, CancellationToken ct = default);
    Task<Result<ExpenseDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<ExpenseDto>> CreateAsync(CreateExpenseRequest request, CancellationToken ct = default);
    Task<Result<ExpenseDto>> UpdateAsync(int id, UpdateExpenseRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<ExpenseDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExpenseDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(ExpenseFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(ExpenseFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExpenseReportDto>> GetReportAsync(ExpenseReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportReportExcelAsync(ExpenseReportFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportReportPdfAsync(ExpenseReportFilterRequest request, bool isArabic, CancellationToken ct = default);
}

public sealed class ExpenseService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    IAuditLogger auditLogger,
    IFinancialPostingService financialPostingService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<ExpenseFilterRequest> filterValidator,
    IValidator<CreateExpenseRequest> createValidator,
    IValidator<UpdateExpenseRequest> updateValidator,
    IValidator<ExpenseReportFilterRequest> reportFilterValidator) : IExpenseService
{
    private const int MaxExportRows = 1000;
    private const int MaxReportPurchaseRows = 200;

    public Task<Result<PagedResult<ExpenseDto>>> GetPagedAsync(ExpenseFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<ExpenseDto>>(Permissions.Expenses.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var page = await ProjectExpenses(BuildExpensesQuery(request)).ToPagedResultAsync(request, ct);
            return Result<PagedResult<ExpenseDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<ExpenseDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseDto>(Permissions.Expenses.View) is { } authError)
            return authError;

        var dto = await ProjectExpenses(db.Expenses.AsNoTracking().Where(e => e.Id == id)).FirstOrDefaultAsync(ct);
        return dto is null
            ? Result<ExpenseDto>.Failure("Expense.NotFound", "Expense not found.", ErrorType.NotFound)
            : Result<ExpenseDto>.Success(dto);
    }

    public Task<Result<ExpenseDto>> CreateAsync(CreateExpenseRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseDto>(Permissions.Expenses.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var refCheck = await ValidateCategoryAndAccountAsync(request.ExpenseCategoryId, request.AccountType, request.BankAccountId, ct);
            if (refCheck.IsFailure)
                return Result<ExpenseDto>.Failure(refCheck.Error!);

            var number = string.IsNullOrWhiteSpace(request.ExpenseNumber)
                ? await GenerateNextNumberAsync(request.ExpenseDate.Year, ct)
                : request.ExpenseNumber.Trim().ToUpperInvariant();

            if (await db.Expenses.AnyAsync(e => e.ExpenseNumber == number, ct))
                return Result<ExpenseDto>.Failure("Expense.DuplicateNumber", $"Expense number '{number}' already exists.", ErrorType.Conflict);

            var entity = new Expense
            {
                ExpenseNumber = number,
                ExpenseDate = request.ExpenseDate,
                ExpenseCategoryId = request.ExpenseCategoryId,
                Classification = ExpenseClassification.Operating,
                Status = DocumentStatus.Draft,
                Amount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero),
                PaymentMethod = request.PaymentMethod,
                AccountType = request.AccountType,
                BankAccountId = request.AccountType == PaymentAccountType.BankAccount ? request.BankAccountId : null,
                Beneficiary = request.Beneficiary.Trim(),
                ReferenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber) ? null : request.ReferenceNumber.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            };

            db.Expenses.Add(entity);
            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Create", nameof(Expense), entity.Id.ToString(), null,
                new { entity.ExpenseNumber, entity.ExpenseCategoryId, entity.Amount, entity.Beneficiary }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    public Task<Result<ExpenseDto>> UpdateAsync(int id, UpdateExpenseRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseDto>(Permissions.Expenses.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (entity is null)
                return Result<ExpenseDto>.Failure("Expense.NotFound", "Expense not found.", ErrorType.NotFound);

            if (entity.Status != DocumentStatus.Draft)
                return Result<ExpenseDto>.Failure("Expense.Immutable", $"Expense '{entity.ExpenseNumber}' is {entity.Status} and cannot be modified.", ErrorType.Validation);

            var refCheck = await ValidateCategoryAndAccountAsync(request.ExpenseCategoryId, request.AccountType, request.BankAccountId, ct);
            if (refCheck.IsFailure)
                return Result<ExpenseDto>.Failure(refCheck.Error!);

            db.SetOriginalRowVersion(entity, request.RowVersion);
            var old = new { entity.ExpenseCategoryId, entity.ExpenseDate, entity.Amount, entity.Beneficiary };

            entity.ExpenseCategoryId = request.ExpenseCategoryId;
            entity.ExpenseDate = request.ExpenseDate;
            entity.Amount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero);
            entity.PaymentMethod = request.PaymentMethod;
            entity.AccountType = request.AccountType;
            entity.BankAccountId = request.AccountType == PaymentAccountType.BankAccount ? request.BankAccountId : null;
            entity.Beneficiary = request.Beneficiary.Trim();
            entity.ReferenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber) ? null : request.ReferenceNumber.Trim();
            entity.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<ExpenseDto>.Failure("Concurrency.Conflict", "Expense was modified by another user. Reload and try again.", ErrorType.Conflict);
            }

            await auditLogger.LogAsync("Update", nameof(Expense), entity.Id.ToString(), old,
                new { entity.ExpenseCategoryId, entity.ExpenseDate, entity.Amount, entity.Beneficiary }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Expenses.Delete) is { } authError)
            return authError;

        var entity = await db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null)
            return Result.Failure("Expense.NotFound", "Expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Draft)
            return Result.Failure("Expense.Immutable", $"Expense '{entity.ExpenseNumber}' is {entity.Status} and cannot be deleted. Cancel via reversal instead.", ErrorType.Validation);

        db.Expenses.Remove(entity);
        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("Delete", nameof(Expense), id.ToString(), new { entity.ExpenseNumber, entity.Amount }, null, ct);

        return Result.Success();
    }

    public async Task<Result<ExpenseDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseDto>(Permissions.Expenses.Approve) is { } authError)
            return authError;

        var entity = await db.Expenses
            .Include(e => e.ExpenseCategory)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<ExpenseDto>.Failure("Expense.NotFound", "Expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Draft)
            return Result<ExpenseDto>.Failure("Expense.InvalidStatusTransition", $"Expense '{entity.ExpenseNumber}' is {entity.Status} and cannot be approved.", ErrorType.Validation);

        var refCheck = await ValidateCategoryAndAccountAsync(entity.ExpenseCategoryId, entity.AccountType, entity.BankAccountId, ct);
        if (refCheck.IsFailure)
            return Result<ExpenseDto>.Failure(refCheck.Error!);

        db.SetOriginalRowVersion(entity, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                entity.MarkApproved(now, actor);
                await db.SaveChangesAsync(innerCt);

                var postRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                    entity.ExpenseDate,
                    FinancialTransactionType.ExpensePayment,
                    FinancialTransactionDirection.Outflow,
                    entity.AccountType,
                    entity.BankAccountId,
                    null,
                    entity.PaymentMethod,
                    entity.Amount,
                    "Beneficiary",
                    null,
                    entity.Beneficiary,
                    entity.Beneficiary,
                    nameof(Expense),
                    entity.Id,
                    entity.ExpenseNumber,
                    IsReversal: false,
                    string.IsNullOrWhiteSpace(entity.Notes) ? entity.ExpenseCategory.NameEn : $"{entity.ExpenseCategory.NameEn} - {entity.Notes}",
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);

                if (postRes.IsFailure)
                    throw new TransactionAbortException(postRes.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync("Approve", nameof(Expense), entity.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new { Status = entity.Status, entity.ExpenseNumber, entity.Amount, entity.Beneficiary },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<ExpenseDto>.Failure(ex.Error);
        }
        catch (DomainException ex)
        {
            return Result<ExpenseDto>.Failure("Expense.DomainError", ex.Message, ErrorType.Validation);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ExpenseDto>.Failure("Concurrency.Conflict", "Expense was modified concurrently. Please reload and try again.", ErrorType.Conflict);
        }

        return await GetByIdAsync(entity.Id, ct);
    }

    public async Task<Result<ExpenseDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseDto>(Permissions.Expenses.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<ExpenseDto>.Failure("Expense.CancelReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var entity = await db.Expenses
            .Include(e => e.ExpenseCategory)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<ExpenseDto>.Failure("Expense.NotFound", "Expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Approved)
            return Result<ExpenseDto>.Failure("Expense.InvalidStatusTransition", $"Only Approved expenses can be cancelled via reversal. Current status is {entity.Status}.", ErrorType.Validation);

        db.SetOriginalRowVersion(entity, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                entity.MarkCancelled(now, actor, request.Reason);
                await db.SaveChangesAsync(innerCt);

                var postRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                    entity.ExpenseDate,
                    FinancialTransactionType.ExpensePayment,
                    FinancialTransactionDirection.Inflow,
                    entity.AccountType,
                    entity.BankAccountId,
                    null,
                    entity.PaymentMethod,
                    entity.Amount,
                    "Beneficiary",
                    null,
                    entity.Beneficiary,
                    entity.Beneficiary,
                    nameof(Expense),
                    entity.Id,
                    entity.ExpenseNumber,
                    IsReversal: true,
                    $"Reversal ({request.Reason.Trim()}): {entity.ExpenseCategory.NameEn}",
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);

                if (postRes.IsFailure)
                    throw new TransactionAbortException(postRes.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync("Cancel", nameof(Expense), entity.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = entity.Status, entity.ExpenseNumber, entity.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<ExpenseDto>.Failure(ex.Error);
        }
        catch (DomainException ex)
        {
            return Result<ExpenseDto>.Failure("Expense.DomainError", ex.Message, ErrorType.Validation);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ExpenseDto>.Failure("Concurrency.Conflict", "Expense was modified concurrently. Please reload and try again.", ErrorType.Conflict);
        }

        return await GetByIdAsync(entity.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(ExpenseFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportExpensesCoreAsync(request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportPdfAsync(ExpenseFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportExpensesCoreAsync(request, isArabic, isPdf: true, ct);

    public Task<Result<ExpenseReportDto>> GetReportAsync(ExpenseReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseReportDto>(Permissions.Expenses.View) is not null &&
            currentUser.CheckPermission<ExpenseReportDto>(Permissions.Reports.View) is not null)
        {
            return Task.FromResult(Result<ExpenseReportDto>.Failure("Auth.Forbidden", "Permission 'Expenses.View' or 'Reports.View' is required.", ErrorType.Forbidden));
        }

        return reportFilterValidator.ValidateAndExecuteAsync(request, () => BuildReportAsync(request, ct), ct);
    }

    public Task<Result<ExportFileResponse>> ExportReportExcelAsync(ExpenseReportFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportReportCoreAsync(request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportReportPdfAsync(ExpenseReportFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportReportCoreAsync(request, isArabic, isPdf: true, ct);

    private async Task<Result<ExpenseReportDto>> BuildReportAsync(ExpenseReportFilterRequest request, CancellationToken ct)
    {
        var canonicalItems = await CanonicalOperatingExpenseQuery.GetApprovedAsync(
            db,
            new CanonicalOperatingExpenseFilter(
                FromDate: request.FromDate,
                ToDate: request.ToDate,
                CategoryId: request.ExpenseCategoryId,
                SourceType: request.SourceType,
                PaymentMethod: request.PaymentMethod,
                AccountType: request.AccountType,
                BankAccountId: request.BankAccountId,
                Classification: ExpenseClassification.Operating,
                Beneficiary: request.Beneficiary,
                Search: request.Search,
                SortBy: request.SortBy,
                SortDescending: string.IsNullOrWhiteSpace(request.SortBy) || request.SortDescending),
            ct);

        var opTotal = decimal.Round(canonicalItems.Sum(x => x.Amount), 2, MidpointRounding.AwayFromZero);

        var opBreakdown = canonicalItems
            .GroupBy(e => new { e.SourceType, e.CategoryId, e.CategoryNameAr, e.CategoryNameEn })
            .Select(g => new
            {
                g.Key.SourceType,
                g.Key.CategoryId,
                g.Key.CategoryNameAr,
                g.Key.CategoryNameEn,
                Count = g.Count(),
                TotalAmount = decimal.Round(g.Sum(x => x.Amount), 2, MidpointRounding.AwayFromZero)
            })
            .OrderByDescending(b => b.TotalAmount)
            .Select(b => new ExpenseCategoryBreakdownDto(
                b.CategoryId,
                b.CategoryNameAr,
                b.CategoryNameEn,
                ExpenseClassification.Operating,
                b.Count,
                b.TotalAmount,
                b.SourceType))
            .ToList();

        var pagedDtos = canonicalItems
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new ExpenseDto(
                Id: x.SourceId,
                ExpenseNumber: x.DocumentNumber,
                ExpenseDate: x.ExpenseDate,
                ExpenseCategoryId: x.CategoryId,
                CategoryCode: x.CategoryCode,
                CategoryNameAr: x.CategoryNameAr,
                CategoryNameEn: x.CategoryNameEn,
                Classification: x.Classification,
                Status: x.Status,
                Amount: decimal.Round(x.Amount, 2, MidpointRounding.AwayFromZero),
                PaymentMethod: x.PaymentMethod,
                AccountType: x.AccountType,
                BankAccountId: x.BankAccountId,
                BankAccountNameAr: x.BankAccountNameAr,
                BankAccountNameEn: x.BankAccountNameEn,
                Beneficiary: x.Beneficiary,
                ReferenceNumber: x.ReferenceNumber,
                Notes: x.Notes,
                CreatedAtUtc: x.CreatedAtUtc,
                CreatedBy: x.CreatedBy,
                ApprovedAtUtc: x.ApprovedAtUtc,
                ApprovedBy: x.ApprovedBy,
                CancelledAtUtc: null,
                CancelledBy: null,
                CancellationReason: null,
                RowVersion: x.RowVersion,
                SourceType: x.SourceType,
                SourceAccountLabelAr: x.AccountNameAr,
                SourceAccountLabelEn: x.AccountNameEn,
                VehicleId: x.VehicleId,
                VehiclePlateNumber: x.VehiclePlateNumber))
            .ToList();

        var opPaged = new PagedResult<ExpenseDto>(pagedDtos, canonicalItems.Count, request.PageNumber, request.PageSize);

        decimal purchaseInvCostTotal = 0m;
        decimal purchaseNonInvTotal = 0m;
        var purchaseRows = new List<PurchaseInvoiceExpenseReportRowDto>();

        // Purchase-related inventory expenses belong exclusively on PurchaseInvoices and are kept separate from Operating P&L totals.
        if (request.IncludePurchaseExpenses && !request.ExpenseCategoryId.HasValue && !request.SourceType.HasValue)
        {
            var pExpQuery = db.PurchaseInvoiceExpenses
                .AsNoTracking()
                .Where(e => e.PurchaseInvoice.Status == DocumentStatus.Approved);

            if (request.FromDate.HasValue)
                pExpQuery = pExpQuery.Where(e => e.PurchaseInvoice.InvoiceDate >= request.FromDate.Value);
            if (request.ToDate.HasValue)
                pExpQuery = pExpQuery.Where(e => e.PurchaseInvoice.InvoiceDate <= request.ToDate.Value);
            if (request.PaymentMethod.HasValue)
                pExpQuery = pExpQuery.Where(e => e.PurchaseInvoice.PaymentMethod == request.PaymentMethod.Value);
            if (request.AccountType.HasValue)
                pExpQuery = pExpQuery.Where(e => e.PurchaseInvoice.PaymentAccountType == request.AccountType.Value);
            if (request.BankAccountId.HasValue)
                pExpQuery = pExpQuery.Where(e => e.PurchaseInvoice.BankAccountId == request.BankAccountId.Value);
            if (!string.IsNullOrWhiteSpace(request.Beneficiary))
            {
                var bTerm = request.Beneficiary.Trim();
                pExpQuery = pExpQuery.Where(e =>
                    e.PurchaseInvoice.Supplier.NameAr.Contains(bTerm) ||
                    e.PurchaseInvoice.Supplier.NameEn.Contains(bTerm));
            }
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                pExpQuery = pExpQuery.Where(e =>
                    e.PurchaseInvoice.InvoiceNumber.Contains(term) ||
                    e.Description.Contains(term) ||
                    e.PurchaseInvoice.Supplier.NameEn.Contains(term) ||
                    e.PurchaseInvoice.Supplier.NameAr.Contains(term));
            }

            purchaseInvCostTotal = await pExpQuery
                .Where(e => e.IncludeInInventoryCost)
                .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

            purchaseNonInvTotal = await pExpQuery
                .Where(e => !e.IncludeInInventoryCost)
                .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

            var pInvCount = await pExpQuery.Where(e => e.IncludeInInventoryCost).CountAsync(ct);
            if (pInvCount > 0)
            {
                opBreakdown.Add(new ExpenseCategoryBreakdownDto(
                    null,
                    "مصاريف مشتريات محملة على تكلفة المخزون",
                    "Purchase Inventory Cost Expenses (Capitalized)",
                    ExpenseClassification.PurchaseInventoryCost,
                    pInvCount,
                    purchaseInvCostTotal));
            }

            purchaseRows = await pExpQuery
                .OrderByDescending(e => e.PurchaseInvoice.InvoiceDate)
                .ThenByDescending(e => e.Id)
                .Take(MaxReportPurchaseRows)
                .Select(e => new PurchaseInvoiceExpenseReportRowDto(
                    e.Id,
                    e.PurchaseInvoiceId,
                    e.PurchaseInvoice.InvoiceNumber,
                    e.PurchaseInvoice.InvoiceDate,
                    e.PurchaseInvoice.SupplierId,
                    e.PurchaseInvoice.Supplier.NameAr,
                    e.PurchaseInvoice.Supplier.NameEn,
                    e.ExpenseType,
                    e.Description,
                    e.Amount,
                    e.IncludeInInventoryCost))
                .ToListAsync(ct);
        }

        return Result<ExpenseReportDto>.Success(new ExpenseReportDto(
            opTotal,
            purchaseInvCostTotal,
            purchaseNonInvTotal,
            opBreakdown,
            opPaged,
            purchaseRows));
    }

    private async Task<Result<ExportFileResponse>> ExportExpensesCoreAsync(ExpenseFilterRequest request, bool isArabic, bool isPdf, CancellationToken ct)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Expenses.Export) is { } authError)
            return authError;

        var rows = await ProjectExpenses(BuildExpensesQuery(request)).Take(MaxExportRows).ToListAsync(ct);
        var sheetName = isArabic ? "المصروفات" : "Expenses";
        var title = isArabic ? "سجل المصروفات التشغيلية" : "Operating Expenses";
        var columns = isArabic
            ? new[]
            {
                new ExportColumn<ExpenseDto>("رقم المصروف", x => x.ExpenseNumber),
                new ExportColumn<ExpenseDto>("التاريخ", x => x.ExpenseDate.ToString("yyyy-MM-dd")),
                new ExportColumn<ExpenseDto>("التصنيف", x => x.CategoryNameAr),
                new ExportColumn<ExpenseDto>("المستفيد", x => x.Beneficiary),
                new ExportColumn<ExpenseDto>("الحالة", x => x.Status.ToString()),
                new ExportColumn<ExpenseDto>("المبلغ", x => x.Amount.ToString("N2"))
            }
            : new[]
            {
                new ExportColumn<ExpenseDto>("Expense #", x => x.ExpenseNumber),
                new ExportColumn<ExpenseDto>("Date", x => x.ExpenseDate.ToString("yyyy-MM-dd")),
                new ExportColumn<ExpenseDto>("Category", x => x.CategoryNameEn),
                new ExportColumn<ExpenseDto>("Beneficiary", x => x.Beneficiary),
                new ExportColumn<ExpenseDto>("Status", x => x.Status.ToString()),
                new ExportColumn<ExpenseDto>("Amount", x => x.Amount.ToString("N2"))
            };

        return isPdf
            ? Result<ExportFileResponse>.Success(pdfExport.ExportTable(title, "Expenses", isArabic, rows, columns))
            : Result<ExportFileResponse>.Success(excelExport.Export(sheetName, "Expenses", rows, columns));
    }

    private async Task<Result<ExportFileResponse>> ExportReportCoreAsync(ExpenseReportFilterRequest request, bool isArabic, bool isPdf, CancellationToken ct)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Expenses.Export) is not null &&
            currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is not null)
        {
            return Result<ExportFileResponse>.Failure("Auth.Forbidden", "Export permission is required.", ErrorType.Forbidden);
        }

        var reportRequest = new ExpenseReportFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            ExpenseCategoryId = request.ExpenseCategoryId,
            SourceType = request.SourceType,
            PaymentMethod = request.PaymentMethod,
            AccountType = request.AccountType,
            BankAccountId = request.BankAccountId,
            Beneficiary = request.Beneficiary,
            Search = request.Search,
            IncludePurchaseExpenses = request.IncludePurchaseExpenses,
            PageNumber = 1,
            PageSize = 10000
        };

        var reportRes = await BuildReportAsync(reportRequest, ct);
        if (reportRes.IsFailure)
            return Result<ExportFileResponse>.Failure(reportRes.Error!);

        var rpt = reportRes.Value!;
        var combined = new List<ExpenseReportExportRow>(rpt.OperatingExpenses.Items.Count + rpt.PurchaseInvoiceExpenses.Count);

        foreach (var op in rpt.OperatingExpenses.Items)
        {
            var srcLabel = CanonicalOperatingExpenseQuery.GetSourceTypeLabel(op.SourceType);
            combined.Add(new ExpenseReportExportRow(
                op.ExpenseDate.ToString("yyyy-MM-dd"),
                isArabic ? srcLabel.NameAr : srcLabel.NameEn,
                isArabic ? op.CategoryNameAr : op.CategoryNameEn,
                op.ExpenseNumber,
                op.Beneficiary,
                op.Amount));
        }

        foreach (var pe in rpt.PurchaseInvoiceExpenses)
        {
            combined.Add(new ExpenseReportExportRow(
                pe.InvoiceDate.ToString("yyyy-MM-dd"),
                pe.IncludeInInventoryCost
                    ? (isArabic ? "تكلفة مخزون (مشتريات)" : "Purchase Inventory Cost")
                    : (isArabic ? "مشتريات غير محملة" : "Purchase (Non-Inventory)"),
                pe.ExpenseType.ToString(),
                pe.PurchaseInvoiceNumber,
                isArabic ? pe.SupplierNameAr : pe.SupplierNameEn,
                pe.Amount));
        }

        var title = isArabic ? "تقرير المصروفات المفصل" : "Expense Classification Report";
        var columns = isArabic
            ? new[]
            {
                new ExportColumn<ExpenseReportExportRow>("التاريخ", x => x.Date),
                new ExportColumn<ExpenseReportExportRow>("التصنيف المحاسبي", x => x.Classification),
                new ExportColumn<ExpenseReportExportRow>("الفئة", x => x.Category),
                new ExportColumn<ExpenseReportExportRow>("المرجع", x => x.Reference),
                new ExportColumn<ExpenseReportExportRow>("المستفيد / المورد", x => x.Party),
                new ExportColumn<ExpenseReportExportRow>("المبلغ", x => x.Amount.ToString("N2"))
            }
            : new[]
            {
                new ExportColumn<ExpenseReportExportRow>("Date", x => x.Date),
                new ExportColumn<ExpenseReportExportRow>("Classification", x => x.Classification),
                new ExportColumn<ExpenseReportExportRow>("Category / Type", x => x.Category),
                new ExportColumn<ExpenseReportExportRow>("Reference #", x => x.Reference),
                new ExportColumn<ExpenseReportExportRow>("Beneficiary / Supplier", x => x.Party),
                new ExportColumn<ExpenseReportExportRow>("Amount", x => x.Amount.ToString("N2"))
            };

        return isPdf
            ? Result<ExportFileResponse>.Success(pdfExport.ExportTable(title, "ExpenseReport", isArabic, combined, columns))
            : Result<ExportFileResponse>.Success(excelExport.Export("ExpenseReport", "ExpenseReport", combined, columns));
    }

    private async Task<Result> ValidateCategoryAndAccountAsync(int categoryId, PaymentAccountType accountType, int? bankAccountId, CancellationToken ct)
    {
        var category = await db.ExpenseCategories
            .AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => new { c.Id, c.IsActive })
            .FirstOrDefaultAsync(ct);

        if (category is null)
            return Result.Failure("ExpenseCategory.NotFound", "Expense category not found.", ErrorType.NotFound);
        if (!category.IsActive)
            return Result.Failure("ExpenseCategory.Inactive", "Selected expense category is inactive.", ErrorType.Validation);

        if (accountType == PaymentAccountType.BankAccount)
        {
            if (!bankAccountId.HasValue || bankAccountId.Value <= 0)
                return Result.Failure("Expense.BankRequired", "Bank account is required when payment account type is BankAccount.", ErrorType.Validation);

            var bank = await db.BankAccounts
                .AsNoTracking()
                .Where(b => b.Id == bankAccountId.Value)
                .Select(b => new { b.Id, b.IsActive })
                .FirstOrDefaultAsync(ct);

            if (bank is null)
                return Result.Failure("BankAccount.NotFound", "Selected bank account was not found.", ErrorType.NotFound);
            if (!bank.IsActive)
                return Result.Failure("BankAccount.Inactive", "Selected bank account is inactive.", ErrorType.Validation);
        }

        return Result.Success();
    }

    private async Task<string> GenerateNextNumberAsync(int year, CancellationToken ct)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var yearPart = runtime.IncludeYearInDocumentNumber ? $"-{year}" : string.Empty;
        var basePrefix = $"EXP{yearPart}-";

        var lastNumber = await db.Expenses
            .AsNoTracking()
            .Where(e => e.ExpenseNumber.StartsWith(basePrefix))
            .OrderByDescending(e => e.Id)
            .Select(e => e.ExpenseNumber)
            .FirstOrDefaultAsync(ct);

        var nextSeq = 1;
        if (!string.IsNullOrWhiteSpace(lastNumber))
        {
            var suffix = lastNumber[basePrefix.Length..];
            if (int.TryParse(suffix, out var parsed))
                nextSeq = parsed + 1;
        }

        return $"{basePrefix}{nextSeq.ToString().PadLeft(Math.Max(4, runtime.DocumentSequenceDigits), '0')}";
    }

    private IQueryable<Expense> BuildExpensesQuery(ExpenseFilterRequest request, bool applyOrdering = true)
    {
        var query = db.Expenses.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(e =>
                e.ExpenseNumber.Contains(term) ||
                e.Beneficiary.Contains(term) ||
                e.ExpenseCategory.NameEn.Contains(term) ||
                e.ExpenseCategory.NameAr.Contains(term) ||
                (e.ReferenceNumber != null && e.ReferenceNumber.Contains(term)));
        }

        if (request.ExpenseCategoryId.HasValue)
            query = query.Where(e => e.ExpenseCategoryId == request.ExpenseCategoryId.Value);
        if (request.Status.HasValue)
            query = query.Where(e => e.Status == request.Status.Value);
        if (request.PaymentMethod.HasValue)
            query = query.Where(e => e.PaymentMethod == request.PaymentMethod.Value);
        if (request.AccountType.HasValue)
            query = query.Where(e => e.AccountType == request.AccountType.Value);
        if (request.BankAccountId.HasValue)
            query = query.Where(e => e.BankAccountId == request.BankAccountId.Value);
        if (!string.IsNullOrWhiteSpace(request.Beneficiary))
        {
            var ben = request.Beneficiary.Trim();
            query = query.Where(e => e.Beneficiary.Contains(ben));
        }
        if (request.FromDate.HasValue)
            query = query.Where(e => e.ExpenseDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(e => e.ExpenseDate <= request.ToDate.Value);

        if (!applyOrdering)
            return query;

        var desc = string.IsNullOrWhiteSpace(request.SortBy) || request.SortDescending;
        return (request.SortBy ?? string.Empty).ToLowerInvariant() switch
        {
            "amount" => desc ? query.OrderByDescending(e => e.Amount).ThenByDescending(e => e.Id) : query.OrderBy(e => e.Amount).ThenBy(e => e.Id),
            "number" => desc ? query.OrderByDescending(e => e.ExpenseNumber).ThenByDescending(e => e.Id) : query.OrderBy(e => e.ExpenseNumber).ThenBy(e => e.Id),
            _ => desc ? query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id) : query.OrderBy(e => e.ExpenseDate).ThenBy(e => e.Id)
        };
    }

    private static IQueryable<ExpenseDto> ProjectExpenses(IQueryable<Expense> query) =>
        query.Select(e => new ExpenseDto(
            e.Id,
            e.ExpenseNumber,
            e.ExpenseDate,
            e.ExpenseCategoryId,
            e.ExpenseCategory.Code,
            e.ExpenseCategory.NameAr,
            e.ExpenseCategory.NameEn,
            e.Classification,
            e.Status,
            e.Amount,
            e.PaymentMethod,
            e.AccountType,
            e.BankAccountId,
            e.BankAccount != null ? e.BankAccount.BankNameAr : null,
            e.BankAccount != null ? e.BankAccount.BankNameEn : null,
            e.Beneficiary,
            e.ReferenceNumber,
            e.Notes,
            e.CreatedAtUtc,
            e.CreatedBy,
            e.ApprovedAtUtc,
            e.ApprovedBy,
            e.CancelledAtUtc,
            e.CancelledBy,
            e.CancellationReason,
            e.RowVersion,
            OperatingExpenseSourceType.Expense,
            e.AccountType == PaymentAccountType.MainCashTreasury
                ? "الخزينة النقدية الرئيسية"
                : (e.BankAccount != null ? e.BankAccount.BankNameAr : "حساب بنكي"),
            e.AccountType == PaymentAccountType.MainCashTreasury
                ? "Main Cash Treasury"
                : (e.BankAccount != null ? e.BankAccount.BankNameEn : "Bank Account"),
            null,
            null));

    private sealed record ExpenseReportExportRow(
        string Date,
        string Classification,
        string Category,
        string Reference,
        string Party,
        decimal Amount);

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
