using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Settings;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public sealed class DocumentNumberingService(
    IApplicationDbContext db,
    ISystemSettingsAccessor settingsAccessor,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : IDocumentNumberingService
{
    private const int MaxConcurrencyRetries = 10;

    public async Task<Result<string>> GenerateNextNumberAsync(
        SystemDocumentType documentType,
        int year,
        CancellationToken ct = default)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var defaultPrefix = ResolveDefaultPrefix(documentType, runtime);
        var digits = runtime.DocumentSequenceDigits;
        var includeYear = runtime.IncludeYearInDocumentNumber;

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            try
            {
                var sequence = await db.DocumentSequences
                    .FirstOrDefaultAsync(s => s.DocumentType == documentType && s.Year == year, ct);

                if (sequence is null)
                {
                    sequence = DocumentSequence.Create(documentType, year, defaultPrefix, digits, includeYear);
                    db.DocumentSequences.Add(sequence);
                }
                else
                {
                    defaultPrefix = sequence.Prefix;
                    digits = sequence.Digits;
                    includeYear = sequence.IncludeYear;
                }

                sequence.LastSequence++;
                sequence.LastAssignedAtUtc = dateTime.UtcNow;

                var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                    sequence.Prefix,
                    sequence.Year,
                    sequence.IncludeYear,
                    sequence.LastSequence,
                    sequence.Digits);

                // Ensure candidate does not collide with existing records
                while (await NumberExistsInTargetTableAsync(documentType, candidate, ct))
                {
                    sequence.LastSequence++;
                    candidate = SettingsFormattingHelper.FormatDocumentNumber(
                        sequence.Prefix,
                        sequence.Year,
                        sequence.IncludeYear,
                        sequence.LastSequence,
                        sequence.Digits);
                }

                await db.SaveChangesAsync(ct);
                return Result<string>.Success(candidate);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                // Retry concurrency conflict with fresh state
                await Task.Delay(15 * attempt, ct);
            }
        }

        return Result<string>.Failure(
            "DocumentNumbering.ConcurrencyExhausted",
            $"Could not generate unique document number for {documentType} after {MaxConcurrencyRetries} attempts.",
            ErrorType.Conflict);
    }

    public async Task<Result<string>> ValidateManualOrGenerateAsync(
        SystemDocumentType documentType,
        string? manualNumber,
        int year,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(manualNumber))
        {
            var trimmed = manualNumber.Trim();
            if (await NumberExistsInTargetTableAsync(documentType, trimmed, ct))
            {
                return Result<string>.Failure(
                    "DocumentNumbering.DuplicateNumber",
                    $"Document number '{trimmed}' already exists.",
                    ErrorType.Conflict);
            }

            return Result<string>.Success(trimmed);
        }

        return await GenerateNextNumberAsync(documentType, year, ct);
    }

    public async Task<IReadOnlyList<DocumentSequenceDto>> GetAllSequencesAsync(
        int? year = null,
        CancellationToken ct = default)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var targetYear = year ?? runtime.FinancialYearStartDate.Year;

        var existingSequences = await db.DocumentSequences
            .Where(s => s.Year == targetYear)
            .ToDictionaryAsync(s => s.DocumentType, ct);

        var allDocTypes = Enum.GetValues<SystemDocumentType>();
        var result = new List<DocumentSequenceDto>(allDocTypes.Length);

        foreach (var docType in allDocTypes)
        {
            if (existingSequences.TryGetValue(docType, out var seq))
            {
                var nextNumber = SettingsFormattingHelper.FormatDocumentNumber(
                    seq.Prefix,
                    seq.Year,
                    seq.IncludeYear,
                    seq.LastSequence + 1,
                    seq.Digits);

                result.Add(new DocumentSequenceDto(
                    seq.Id,
                    (SystemDocumentTypeContract)seq.DocumentType,
                    GetDocumentTypeName(seq.DocumentType, true),
                    GetDocumentTypeName(seq.DocumentType, false),
                    seq.Year,
                    seq.LastSequence,
                    seq.Prefix,
                    seq.Digits,
                    seq.IncludeYear,
                    nextNumber,
                    seq.LastAssignedAtUtc,
                    seq.RowVersion));
            }
            else
            {
                var prefix = ResolveDefaultPrefix(docType, runtime);
                var nextNumber = SettingsFormattingHelper.FormatDocumentNumber(
                    prefix,
                    targetYear,
                    runtime.IncludeYearInDocumentNumber,
                    1,
                    runtime.DocumentSequenceDigits);

                result.Add(new DocumentSequenceDto(
                    0,
                    (SystemDocumentTypeContract)docType,
                    GetDocumentTypeName(docType, true),
                    GetDocumentTypeName(docType, false),
                    targetYear,
                    0,
                    prefix,
                    runtime.DocumentSequenceDigits,
                    runtime.IncludeYearInDocumentNumber,
                    nextNumber,
                    dateTime.UtcNow,
                    []));
            }
        }

        return result.OrderBy(x => (int)x.DocumentType).ToList();
    }

    public async Task<Result<DocumentSequenceDto>> UpdateSequenceAsync(
        SystemDocumentType documentType,
        int year,
        UpdateDocumentSequenceRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<DocumentSequenceDto>(Permissions.SystemAdmin.DocumentNumberingManage) is { } authError)
            return authError;

        var sequence = await db.DocumentSequences
            .FirstOrDefaultAsync(s => s.DocumentType == documentType && s.Year == year, ct);

        if (sequence is null)
        {
            sequence = DocumentSequence.Create(documentType, year, request.Prefix.Trim(), request.Digits, request.IncludeYear);
            if (request.NextSequence.HasValue)
                sequence.LastSequence = Math.Max(0, request.NextSequence.Value - 1);

            db.DocumentSequences.Add(sequence);
        }
        else
        {
            sequence.Prefix = request.Prefix.Trim();
            sequence.Digits = request.Digits;
            sequence.IncludeYear = request.IncludeYear;
            if (request.NextSequence.HasValue)
                sequence.LastSequence = Math.Max(0, request.NextSequence.Value - 1);
            sequence.LastAssignedAtUtc = dateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        var nextPreview = SettingsFormattingHelper.FormatDocumentNumber(
            sequence.Prefix,
            sequence.Year,
            sequence.IncludeYear,
            sequence.LastSequence + 1,
            sequence.Digits);

        return Result<DocumentSequenceDto>.Success(new DocumentSequenceDto(
            sequence.Id,
            (SystemDocumentTypeContract)sequence.DocumentType,
            GetDocumentTypeName(sequence.DocumentType, true),
            GetDocumentTypeName(sequence.DocumentType, false),
            sequence.Year,
            sequence.LastSequence,
            sequence.Prefix,
            sequence.Digits,
            sequence.IncludeYear,
            nextPreview,
            sequence.LastAssignedAtUtc,
            sequence.RowVersion));
    }

    private static string ResolveDefaultPrefix(SystemDocumentType type, RuntimeSettingsDto settings) =>
        type switch
        {
            SystemDocumentType.SalesInvoice => settings.SalesInvoicePrefix,
            SystemDocumentType.PurchaseInvoice => settings.PurchaseInvoicePrefix,
            SystemDocumentType.SalesReturn => settings.SalesReturnPrefix,
            SystemDocumentType.PurchaseReturn => settings.PurchaseReturnPrefix,
            SystemDocumentType.GoodsReceipt => "GR-",
            SystemDocumentType.GoodsIssue => "GI-",
            SystemDocumentType.WarehouseTransfer => settings.InventoryTransferPrefix,
            SystemDocumentType.StockAdjustment => "ADJ-",
            SystemDocumentType.Expense => "EXP-",
            SystemDocumentType.ReceiptVoucher => settings.ReceiptPrefix,
            SystemDocumentType.PaymentVoucher => settings.PaymentPrefix,
            SystemDocumentType.InventoryOpening => "OPN-INV-",
            SystemDocumentType.FinancialOpening => "OPN-FIN-",
            _ => "DOC-"
        };

    private static string GetDocumentTypeName(SystemDocumentType type, bool isArabic) =>
        type switch
        {
            SystemDocumentType.SalesInvoice => isArabic ? "فاتورة مبيعات" : "Sales Invoice",
            SystemDocumentType.PurchaseInvoice => isArabic ? "فاتورة مشتريات" : "Purchase Invoice",
            SystemDocumentType.SalesReturn => isArabic ? "مرتجع مبيعات" : "Sales Return",
            SystemDocumentType.PurchaseReturn => isArabic ? "مرتجع مشتريات" : "Purchase Return",
            SystemDocumentType.GoodsReceipt => isArabic ? "إذن إضافة مخزنية" : "Goods Receipt",
            SystemDocumentType.GoodsIssue => isArabic ? "إذن صرف مخزني" : "Goods Issue",
            SystemDocumentType.WarehouseTransfer => isArabic ? "تحويل بين المستودعات" : "Warehouse Transfer",
            SystemDocumentType.StockAdjustment => isArabic ? "تسوية مخزنية" : "Stock Adjustment",
            SystemDocumentType.Expense => isArabic ? "سند مصروفات" : "Expense Voucher",
            SystemDocumentType.ReceiptVoucher => isArabic ? "سند قبض" : "Receipt Voucher",
            SystemDocumentType.PaymentVoucher => isArabic ? "سند صرف" : "Payment Voucher",
            SystemDocumentType.InventoryOpening => isArabic ? "رصيد افتتاحي للمخزون" : "Inventory Opening Stock",
            SystemDocumentType.FinancialOpening => isArabic ? "أرصدة مالية افتتاحية" : "Financial Opening Balances",
            _ => type.ToString()
        };

    private async Task<bool> NumberExistsInTargetTableAsync(SystemDocumentType type, string number, CancellationToken ct) =>
        type switch
        {
            SystemDocumentType.SalesInvoice => await db.SalesInvoices.AnyAsync(x => x.InvoiceNumber == number, ct),
            SystemDocumentType.PurchaseInvoice => await db.PurchaseInvoices.AnyAsync(x => x.InvoiceNumber == number, ct),
            SystemDocumentType.SalesReturn => await db.SalesReturns.AnyAsync(x => x.ReturnNumber == number, ct),
            SystemDocumentType.PurchaseReturn => await db.PurchaseReturns.AnyAsync(x => x.ReturnNumber == number, ct),
            SystemDocumentType.GoodsReceipt or
            SystemDocumentType.GoodsIssue or
            SystemDocumentType.WarehouseTransfer or
            SystemDocumentType.StockAdjustment or
            SystemDocumentType.InventoryOpening => await db.InventoryDocuments.AnyAsync(x => x.DocumentNumber == number, ct),
            SystemDocumentType.Expense => await db.Expenses.AnyAsync(x => x.ExpenseNumber == number, ct),
            SystemDocumentType.ReceiptVoucher or
            SystemDocumentType.PaymentVoucher or
            SystemDocumentType.FinancialOpening => await db.FinancialVouchers.AnyAsync(x => x.VoucherNumber == number, ct),
            _ => false
        };
}
