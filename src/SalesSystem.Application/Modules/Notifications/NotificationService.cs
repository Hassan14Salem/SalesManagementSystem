using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Notifications;
using SalesSystem.Domain.Entities.Notifications;
using SalesSystem.Domain.Entities.Settings;
using ContractCategory = SalesSystem.Contracts.Notifications.NotificationCategory;
using DomainCategory = SalesSystem.Domain.Entities.Notifications.NotificationCategory;
using DomainSeverity = SalesSystem.Domain.Entities.Notifications.NotificationSeverity;
using DomainType = SalesSystem.Domain.Entities.Notifications.NotificationType;

namespace SalesSystem.Application.Modules.Notifications;

public sealed class NotificationService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTimeProvider,
    IValidator<NotificationFilterRequest> filterValidator,
    IValidator<UpdateNotificationSettingsRequest> settingsValidator,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task<Result<PagedResult<NotificationDto>>> GetNotificationsAsync(
        NotificationFilterRequest request,
        CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated || !currentUser.UserId.HasValue)
            return Result<PagedResult<NotificationDto>>.Failure("Auth.Unauthorized", "User is not authenticated.", ErrorType.Unauthorized);

        var validationResult = await filterValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
            return Result<PagedResult<NotificationDto>>.Failure(
                validationResult.Errors.First().PropertyName,
                validationResult.Errors.First().ErrorMessage,
                ErrorType.Validation);

        int currentUserId = currentUser.UserId.Value;
        var query = BuildBaseVisibleQuery(currentUserId);

        // Filters
        if (request.Category.HasValue)
        {
            var domainCategory = (DomainCategory)request.Category.Value;
            query = query.Where(n => n.Category == domainCategory);
        }

        if (request.Type.HasValue)
        {
            var domainType = (DomainType)request.Type.Value;
            query = query.Where(n => n.Type == domainType);
        }

        if (request.Severity.HasValue)
        {
            var domainSeverity = (DomainSeverity)request.Severity.Value;
            query = query.Where(n => n.Severity == domainSeverity);
        }

        if (request.WarehouseId.HasValue)
        {
            query = query.Where(n => n.WarehouseId == request.WarehouseId.Value);
        }

        if (request.IsRead.HasValue)
        {
            if (request.IsRead.Value)
            {
                query = query.Where(n => n.ReadStates.Any(r => r.UserId == currentUserId && r.IsRead));
            }
            else
            {
                query = query.Where(n => !n.ReadStates.Any(r => r.UserId == currentUserId && r.IsRead));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            var term = request.SearchTerm.Trim().ToLower();
            query = query.Where(n =>
                n.TitleAr.ToLower().Contains(term) ||
                n.TitleEn.ToLower().Contains(term) ||
                n.DescriptionAr.ToLower().Contains(term) ||
                n.DescriptionEn.ToLower().Contains(term) ||
                (n.ReferenceNumber != null && n.ReferenceNumber.ToLower().Contains(term)));
        }

        int totalCount = await query.CountAsync(ct);

        int pageNumber = Math.Max(1, request.PageNumber);
        int pageSize = Math.Clamp(request.PageSize, 1, 100);

        var items = await query
            .OrderByDescending(n => n.TimestampUtc)
            .ThenByDescending(n => n.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(
                n.Id,
                (SalesSystem.Contracts.Notifications.NotificationCategory)n.Category,
                (SalesSystem.Contracts.Notifications.NotificationType)n.Type,
                (SalesSystem.Contracts.Notifications.NotificationSeverity)n.Severity,
                n.TitleAr,
                n.TitleEn,
                n.DescriptionAr,
                n.DescriptionEn,
                n.TimestampUtc,
                n.WarehouseId,
                n.Warehouse != null ? n.Warehouse.NameAr : null,
                n.Warehouse != null ? n.Warehouse.NameEn : null,
                n.RequiredPermission,
                n.TargetUserId,
                n.EntityType,
                n.EntityId,
                n.ReferenceNumber,
                n.ReadStates.Any(r => r.UserId == currentUserId && r.IsRead),
                n.ReadStates.Where(r => r.UserId == currentUserId && r.IsRead)
                    .Select(r => (DateTimeOffset?)r.ReadAtUtc)
                    .FirstOrDefault()))
            .ToListAsync(ct);

        return Result<PagedResult<NotificationDto>>.Success(new PagedResult<NotificationDto>(items, totalCount, pageNumber, pageSize));
    }

    public async Task<Result<NotificationSummaryDto>> GetSummaryAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated || !currentUser.UserId.HasValue)
            return Result<NotificationSummaryDto>.Failure("Auth.Unauthorized", "User is not authenticated.", ErrorType.Unauthorized);

        int currentUserId = currentUser.UserId.Value;
        var unreadQuery = BuildBaseVisibleQuery(currentUserId)
            .Where(n => !n.ReadStates.Any(r => r.UserId == currentUserId && r.IsRead));

        var unreadCounts = await unreadQuery
            .GroupBy(n => new { n.Category, n.Severity })
            .Select(g => new { g.Key.Category, g.Key.Severity, Count = g.Count() })
            .ToListAsync(ct);

        int totalUnread = unreadCounts.Sum(x => x.Count);
        int invUnread = unreadCounts.Where(x => x.Category == SalesSystem.Domain.Entities.Notifications.NotificationCategory.Inventory).Sum(x => x.Count);
        int custUnread = unreadCounts.Where(x => x.Category == SalesSystem.Domain.Entities.Notifications.NotificationCategory.CustomerFinancial).Sum(x => x.Count);
        int suppUnread = unreadCounts.Where(x => x.Category == SalesSystem.Domain.Entities.Notifications.NotificationCategory.SupplierFinancial).Sum(x => x.Count);
        int backupUnread = unreadCounts.Where(x => x.Category == SalesSystem.Domain.Entities.Notifications.NotificationCategory.Backup).Sum(x => x.Count);
        int criticalCount = unreadCounts.Where(x => x.Severity == SalesSystem.Domain.Entities.Notifications.NotificationSeverity.Critical).Sum(x => x.Count);

        return Result<NotificationSummaryDto>.Success(new NotificationSummaryDto(
            totalUnread,
            invUnread,
            custUnread,
            suppUnread,
            backupUnread,
            criticalCount));
    }

    public async Task<Result> MarkAsReadAsync(int notificationId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated || !currentUser.UserId.HasValue)
            return Result.Failure("Auth.Unauthorized", "User is not authenticated.", ErrorType.Unauthorized);

        int currentUserId = currentUser.UserId.Value;

        var notification = await BuildBaseVisibleQuery(currentUserId)
            .FirstOrDefaultAsync(n => n.Id == notificationId, ct);

        if (notification == null)
            return Result.Failure("Notification.NotFound", "Notification was not found or access is denied.", ErrorType.NotFound);

        var readRecord = await db.NotificationUserReads
            .FirstOrDefaultAsync(r => r.NotificationId == notificationId && r.UserId == currentUserId, ct);

        if (readRecord != null)
        {
            readRecord.IsRead = true;
            readRecord.ReadAtUtc = dateTimeProvider.UtcNow;
        }
        else
        {
            db.NotificationUserReads.Add(new NotificationUserRead
            {
                NotificationId = notificationId,
                UserId = currentUserId,
                IsRead = true,
                ReadAtUtc = dateTimeProvider.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> MarkAllAsReadAsync(
        ContractCategory? category = null,
        CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated || !currentUser.UserId.HasValue)
            return Result.Failure("Auth.Unauthorized", "User is not authenticated.", ErrorType.Unauthorized);

        int currentUserId = currentUser.UserId.Value;
        var query = BuildBaseVisibleQuery(currentUserId)
            .Where(n => !n.ReadStates.Any(r => r.UserId == currentUserId && r.IsRead));

        if (category.HasValue)
        {
            var domainCategory = (DomainCategory)category.Value;
            query = query.Where(n => n.Category == domainCategory);
        }

        var unreadNotificationIds = await query.Select(n => n.Id).ToListAsync(ct);
        if (unreadNotificationIds.Count == 0)
            return Result.Success();

        var existingReads = await db.NotificationUserReads
            .Where(r => r.UserId == currentUserId && unreadNotificationIds.Contains(r.NotificationId))
            .ToDictionaryAsync(r => r.NotificationId, ct);

        var now = dateTimeProvider.UtcNow;
        foreach (var id in unreadNotificationIds)
        {
            if (existingReads.TryGetValue(id, out var readRecord))
            {
                readRecord.IsRead = true;
                readRecord.ReadAtUtc = now;
            }
            else
            {
                db.NotificationUserReads.Add(new NotificationUserRead
                {
                    NotificationId = id,
                    UserId = currentUserId,
                    IsRead = true,
                    ReadAtUtc = now
                });
            }
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<int>> GenerateNotificationsAsync(CancellationToken ct = default)
    {
        var settings = await db.SystemSettings
            .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, ct)
            ?? SystemSetting.CreateDefault(dateTimeProvider.UtcNow.Year);

        var today = DateOnly.FromDateTime(dateTimeProvider.UtcNow.Date);
        var nowUtc = dateTimeProvider.UtcNow;

        // Load recent keys within the last 2 days to prevent generating duplicate notifications repeatedly
        var recentCutoff = nowUtc.AddDays(-2);
        var existingKeys = (await db.Notifications.AsNoTracking()
            .Where(n => n.CreatedAtUtc >= recentCutoff)
            .Select(n => n.DeduplicationKey)
            .ToListAsync(ct)).ToHashSet();

        var newNotifications = new List<AppNotification>();

        void TryAddNotification(
            DomainCategory category,
            DomainType type,
            DomainSeverity severity,
            string titleAr,
            string titleEn,
            string descAr,
            string descEn,
            int? warehouseId,
            string? requiredPermission,
            string? entityType,
            string? entityId,
            string? refNumber,
            string dedupKey)
        {
            if (existingKeys.Contains(dedupKey)) return;

            newNotifications.Add(new AppNotification
            {
                Category = category,
                Type = type,
                Severity = severity,
                TitleAr = titleAr,
                TitleEn = titleEn,
                DescriptionAr = descAr,
                DescriptionEn = descEn,
                TimestampUtc = nowUtc,
                WarehouseId = warehouseId,
                RequiredPermission = requiredPermission,
                TargetUserId = null,
                EntityType = entityType,
                EntityId = entityId,
                ReferenceNumber = refNumber,
                DeduplicationKey = dedupKey,
                IsDismissed = false
            });

            existingKeys.Add(dedupKey);
        }

        // ==========================================
        // 1. INVENTORY NOTIFICATIONS
        // ==========================================
        if (settings.EnableInventoryNotifications)
        {
            // A. Stock Zero (Out of Stock)
            if (settings.NotifyStockZero)
            {
                var zeroBalances = await db.StockBalances.AsNoTracking()
                    .Include(b => b.Product)
                    .Include(b => b.Warehouse)
                    .Where(b => b.Product.IsActive && b.Warehouse.IsActive && b.QuantityOnHand <= 0)
                    .ToListAsync(ct);

                foreach (var b in zeroBalances)
                {
                    TryAddNotification(
                        DomainCategory.Inventory,
                        DomainType.StockZero,
                        DomainSeverity.Critical,
                        "نفاد مخزون الصنف",
                        "Out of Stock Alert",
                        $"نفد رصيد الصنف '{b.Product.NameAr}' ({b.Product.Code}) بالكامل في مستودع '{b.Warehouse.NameAr}'.",
                        $"Product '{b.Product.NameEn}' ({b.Product.Code}) is out of stock in warehouse '{b.Warehouse.NameEn}'.",
                        b.WarehouseId,
                        Permissions.Inventory.View,
                        "Product",
                        b.ProductId.ToString(),
                        b.Product.Code,
                        $"INV_ZERO:P={b.ProductId}:W={b.WarehouseId}:{today:yyyyMMdd}");
                }
            }

            // B. Stock Below Minimum
            if (settings.NotifyStockBelowMinimum)
            {
                var lowBalances = await db.StockBalances.AsNoTracking()
                    .Include(b => b.Product)
                    .Include(b => b.Warehouse)
                    .Where(b => b.Product.IsActive && b.Warehouse.IsActive && b.QuantityOnHand > 0)
                    .ToListAsync(ct);

                foreach (var b in lowBalances)
                {
                    decimal threshold = settings.DefaultMinimumStockThreshold;
                    if (b.QuantityOnHand < threshold)
                    {
                        TryAddNotification(
                            DomainCategory.Inventory,
                            DomainType.StockBelowMinimum,
                            DomainSeverity.Warning,
                            "المخزون تحت الحد الأدنى",
                            "Stock Below Minimum",
                            $"الرصيد الحالي ({QuantityFormatting.Format(b.QuantityOnHand)}) أقل من الحد الأدنى ({QuantityFormatting.Format(threshold)}) للصنف '{b.Product.NameAr}' في مستودع '{b.Warehouse.NameAr}'.",
                            $"Current stock ({QuantityFormatting.Format(b.QuantityOnHand)}) is below minimum ({QuantityFormatting.Format(threshold)}) for product '{b.Product.NameEn}' in warehouse '{b.Warehouse.NameEn}'.",
                            b.WarehouseId,
                            Permissions.Inventory.View,
                            "Product",
                            b.ProductId.ToString(),
                            b.Product.Code,
                            $"INV_LOW:P={b.ProductId}:W={b.WarehouseId}:{today:yyyyMMdd}");
                    }
                }
            }

            // C. Product Near Expiration
            if (settings.NotifyProductNearExpiration)
            {
                int expDays = settings.ExpiryWarningDays > 0 ? settings.ExpiryWarningDays : 30;
                var batches = await db.StockBalances.AsNoTracking()
                    .Include(b => b.Product)
                    .Include(b => b.Warehouse)
                    .Include(b => b.ProductBatch)
                    .Where(b => b.Product.IsActive && b.Warehouse.IsActive &&
                                b.ProductBatchId != null && b.ProductBatch != null &&
                                b.ProductBatch.ExpirationDate.HasValue &&
                                b.ProductBatch.ExpirationDate.Value >= today &&
                                b.QuantityOnHand > 0)
                    .ToListAsync(ct);

                foreach (var b in batches)
                {
                    int daysLeft = b.ProductBatch!.ExpirationDate!.Value.DayNumber - today.DayNumber;
                    if (daysLeft <= expDays)
                    {
                        TryAddNotification(
                            DomainCategory.Inventory,
                            DomainType.ProductNearExpiration,
                            DomainSeverity.Warning,
                            "صنف قارب على انتهاء الصلاحية",
                            "Product Near Expiration",
                            $"الدفعة '{b.ProductBatch.BatchNumber}' للصنف '{b.Product.NameAr}' تنتهي صلاحيتها خلال {daysLeft} يوم ({b.ProductBatch.ExpirationDate:yyyy-MM-dd}) في مستودع '{b.Warehouse.NameAr}'.",
                            $"Batch '{b.ProductBatch.BatchNumber}' for product '{b.Product.NameEn}' expires in {daysLeft} days ({b.ProductBatch.ExpirationDate:yyyy-MM-dd}) in warehouse '{b.Warehouse.NameEn}'.",
                            b.WarehouseId,
                            Permissions.Inventory.View,
                            "ProductBatch",
                            b.ProductBatchId.ToString(),
                            b.ProductBatch.BatchNumber,
                            $"INV_NEAR_EXP:B={b.ProductBatchId}:W={b.WarehouseId}:{today:yyyyMMdd}");
                    }
                }
            }

            // D. Product Expired
            if (settings.NotifyProductExpired)
            {
                var expiredBatches = await db.StockBalances.AsNoTracking()
                    .Include(b => b.Product)
                    .Include(b => b.Warehouse)
                    .Include(b => b.ProductBatch)
                    .Where(b => b.Product.IsActive && b.Warehouse.IsActive &&
                                b.ProductBatchId != null && b.ProductBatch != null &&
                                b.ProductBatch.ExpirationDate.HasValue &&
                                b.ProductBatch.ExpirationDate.Value < today &&
                                b.QuantityOnHand > 0)
                    .ToListAsync(ct);

                foreach (var b in expiredBatches)
                {
                    TryAddNotification(
                        DomainCategory.Inventory,
                        DomainType.ProductExpired,
                        DomainSeverity.Critical,
                        "صنف منتهي الصلاحية",
                        "Product Expired Alert",
                        $"الدفعة '{b.ProductBatch!.BatchNumber}' للصنف '{b.Product.NameAr}' منتهية الصلاحية منذ {b.ProductBatch.ExpirationDate:yyyy-MM-dd} في مستودع '{b.Warehouse.NameAr}' (الكمية: {b.QuantityOnHand:N2}).",
                        $"Batch '{b.ProductBatch.BatchNumber}' for product '{b.Product.NameEn}' expired on {b.ProductBatch.ExpirationDate:yyyy-MM-dd} in warehouse '{b.Warehouse.NameEn}' (Qty: {b.QuantityOnHand:N2}).",
                        b.WarehouseId,
                        Permissions.Inventory.View,
                        "ProductBatch",
                        b.ProductBatchId.ToString(),
                        b.ProductBatch.BatchNumber,
                        $"INV_EXPIRED:B={b.ProductBatchId}:W={b.WarehouseId}:{today:yyyyMMdd}");
                }
            }
        }

        // ==========================================
        // 2. CUSTOMER FINANCIAL NOTIFICATIONS
        // ==========================================
        if (settings.EnableCustomerFinancialNotifications)
        {
            int creditReminderDays = settings.OverdueBalanceReminderDays > 0 ? settings.OverdueBalanceReminderDays : 15;
            int dueSoonDays = settings.CustomerPaymentDueSoonDays > 0 ? settings.CustomerPaymentDueSoonDays : 3;

            var activeCreditSales = await db.SalesInvoices.AsNoTracking()
                .Include(i => i.Customer)
                .Include(i => i.Warehouse)
                .Where(i => i.Status == DocumentStatus.Approved &&
                            (i.PaymentType == SalesPaymentType.Credit || i.PaymentType == SalesPaymentType.Partial) &&
                            i.RemainingAmount > 0)
                .ToListAsync(ct);

            foreach (var inv in activeCreditSales)
            {
                var dueDate = inv.InvoiceDate.AddDays(creditReminderDays);
                if (settings.NotifyCustomerPaymentOverdue && today > dueDate)
                {
                    int daysOverdue = today.DayNumber - dueDate.DayNumber;
                    TryAddNotification(
                        DomainCategory.CustomerFinancial,
                        DomainType.CustomerPaymentOverdue,
                        DomainSeverity.Critical,
                        "فاتورة مبيعات متأخرة السداد",
                        "Overdue Sales Invoice",
                        $"فاتورة المبيعات {inv.InvoiceNumber} للعميل '{inv.Customer.NameAr}' متأخرة منذ {daysOverdue} يوم (تاريخ الاستحقاق: {dueDate:yyyy-MM-dd})، المتبقي: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                        $"Sales invoice {inv.InvoiceNumber} for customer '{inv.Customer.NameEn}' is overdue by {daysOverdue} days (Due: {dueDate:yyyy-MM-dd}), balance: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                        inv.WarehouseId,
                        Permissions.Sales.View,
                        "SalesInvoice",
                        inv.Id.ToString(),
                        inv.InvoiceNumber,
                        $"CUST_OVERDUE:I={inv.Id}:{today:yyyyMMdd}");
                }
                else if (settings.NotifyCustomerPaymentDueSoon && today <= dueDate)
                {
                    int daysLeft = dueDate.DayNumber - today.DayNumber;
                    if (daysLeft <= dueSoonDays)
                    {
                        TryAddNotification(
                            DomainCategory.CustomerFinancial,
                            DomainType.CustomerPaymentDueSoon,
                            DomainSeverity.Warning,
                            "فاتورة مبيعات تستحق السداد قريباً",
                            "Sales Invoice Due Soon",
                            $"فاتورة المبيعات {inv.InvoiceNumber} للعميل '{inv.Customer.NameAr}' تستحق السداد خلال {daysLeft} يوم ({dueDate:yyyy-MM-dd})، المتبقي: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                            $"Sales invoice {inv.InvoiceNumber} for customer '{inv.Customer.NameEn}' is due in {daysLeft} days ({dueDate:yyyy-MM-dd}), balance: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                            inv.WarehouseId,
                            Permissions.Sales.View,
                            "SalesInvoice",
                            inv.Id.ToString(),
                            inv.InvoiceNumber,
                            $"CUST_DUE_SOON:I={inv.Id}:{today:yyyyMMdd}");
                    }
                }
            }

            // C. Customer Credit Limit Warning
            if (settings.NotifyCustomerCreditLimitWarning)
            {
                var customersWithLimit = await db.CustomerBalances.AsNoTracking()
                    .Include(b => b.Customer)
                    .Where(b => b.Customer.IsActive && b.Customer.CreditLimit > 0 && b.ReceivableBalance >= b.Customer.CreditLimit * 0.9m)
                    .ToListAsync(ct);

                foreach (var b in customersWithLimit)
                {
                    bool isExceeded = b.ReceivableBalance >= b.Customer.CreditLimit;
                    TryAddNotification(
                        DomainCategory.CustomerFinancial,
                        DomainType.CustomerCreditLimitWarning,
                        isExceeded ? DomainSeverity.Critical : DomainSeverity.Warning,
                        isExceeded ? "تجاوز الحد الائتماني للعميل" : "تحذير اقتراب من الحد الائتماني",
                        isExceeded ? "Customer Credit Limit Exceeded" : "Customer Near Credit Limit",
                        $"رصيد العميل '{b.Customer.NameAr}' بلغ ({b.ReceivableBalance:N2} {settings.CurrencySymbol}) وتجاوز/قارب الحد الائتماني المعتمد ({b.Customer.CreditLimit:N2} {settings.CurrencySymbol}).",
                        $"Customer '{b.Customer.NameEn}' receivable is ({b.ReceivableBalance:N2} {settings.CurrencySymbol}) approaching or exceeding credit limit ({b.Customer.CreditLimit:N2} {settings.CurrencySymbol}).",
                        null,
                        Permissions.Sales.View,
                        "Customer",
                        b.CustomerId.ToString(),
                        b.Customer.Code,
                        $"CUST_CREDIT:C={b.CustomerId}:{today:yyyyMMdd}");
                }
            }
        }

        // ==========================================
        // 3. SUPPLIER FINANCIAL NOTIFICATIONS
        // ==========================================
        if (settings.EnableSupplierFinancialNotifications)
        {
            int supplierCreditDays = settings.OverdueBalanceReminderDays > 0 ? settings.OverdueBalanceReminderDays : 15;
            int supplierDueSoonDays = settings.SupplierPaymentDueSoonDays > 0 ? settings.SupplierPaymentDueSoonDays : 3;

            var activeCreditPurchases = await db.PurchaseInvoices.AsNoTracking()
                .Include(i => i.Supplier)
                .Include(i => i.Warehouse)
                .Where(i => i.Status == DocumentStatus.Approved &&
                            i.PaymentType == PurchasePaymentType.Credit &&
                            i.RemainingAmount > 0)
                .ToListAsync(ct);

            foreach (var inv in activeCreditPurchases)
            {
                var dueDate = inv.InvoiceDate.AddDays(supplierCreditDays);
                if (settings.NotifySupplierPaymentDue && today > dueDate)
                {
                    int daysOverdue = today.DayNumber - dueDate.DayNumber;
                    TryAddNotification(
                        DomainCategory.SupplierFinancial,
                        DomainType.SupplierPaymentDue,
                        DomainSeverity.Critical,
                        "فاتورة مشتريات مستحقة السداد",
                        "Supplier Payment Overdue",
                        $"فاتورة المشتريات {inv.InvoiceNumber} للمورد '{inv.Supplier.NameAr}' مستحقة منذ {daysOverdue} يوم (تاريخ الاستحقاق: {dueDate:yyyy-MM-dd})، المستحق: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                        $"Purchase invoice {inv.InvoiceNumber} for supplier '{inv.Supplier.NameEn}' is overdue by {daysOverdue} days (Due: {dueDate:yyyy-MM-dd}), due amount: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                        inv.WarehouseId,
                        Permissions.Purchasing.View,
                        "PurchaseInvoice",
                        inv.Id.ToString(),
                        inv.InvoiceNumber,
                        $"SUPP_OVERDUE:I={inv.Id}:{today:yyyyMMdd}");
                }
                else if (settings.NotifySupplierPayableReminder && today <= dueDate)
                {
                    int daysLeft = dueDate.DayNumber - today.DayNumber;
                    if (daysLeft <= supplierDueSoonDays)
                    {
                        TryAddNotification(
                            DomainCategory.SupplierFinancial,
                            DomainType.SupplierPayableReminder,
                            DomainSeverity.Info,
                            "تذكير بمستحقات مورد",
                            "Supplier Payable Reminder",
                            $"فاتورة المشتريات {inv.InvoiceNumber} للمورد '{inv.Supplier.NameAr}' تستحق السداد خلال {daysLeft} يوم ({dueDate:yyyy-MM-dd})، المستحق: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                            $"Purchase invoice {inv.InvoiceNumber} for supplier '{inv.Supplier.NameEn}' is due in {daysLeft} days ({dueDate:yyyy-MM-dd}), amount: {inv.RemainingAmount:N2} {settings.CurrencySymbol}.",
                            inv.WarehouseId,
                            Permissions.Purchasing.View,
                            "PurchaseInvoice",
                            inv.Id.ToString(),
                            inv.InvoiceNumber,
                            $"SUPP_DUE_SOON:I={inv.Id}:{today:yyyyMMdd}");
                    }
                }
            }
        }

        // ==========================================
        // 4. BACKUP NOTIFICATIONS
        // ==========================================
        if (settings.EnableBackupNotifications && settings.NotifyBackupReminder)
        {
            int reminderIntervalDays = settings.BackupReminderDays > 0 ? settings.BackupReminderDays : 7;
            bool backupOverdue = !settings.LastBackupAtUtc.HasValue ||
                                 (nowUtc - settings.LastBackupAtUtc.Value).TotalDays >= reminderIntervalDays;

            if (backupOverdue)
            {
                int daysSince = settings.LastBackupAtUtc.HasValue
                    ? (int)(nowUtc - settings.LastBackupAtUtc.Value).TotalDays
                    : reminderIntervalDays;

                TryAddNotification(
                    DomainCategory.Backup,
                    DomainType.BackupReminder,
                    DomainSeverity.Warning,
                    "تذكير بالنسخ الاحتياطي للنظام",
                    "Database Backup Reminder",
                    $"لم يتم إنشاء نسخة احتياطية لقاعدة البيانات منذ {daysSince} يوماً. يرجى أخذ نسخة احتياطية دورية لحماية البيانات.",
                    $"No database backup has been taken for {daysSince} days. Please take a periodic backup to safeguard company data.",
                    null,
                    Permissions.SystemAdmin.BackupManage,
                    "Backup",
                    null,
                    null,
                    $"BACKUP_REMINDER:{today:yyyyMMdd}");
            }
        }

        if (newNotifications.Count > 0)
        {
            db.Notifications.AddRange(newNotifications);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Generated {Count} new in-app notifications.", newNotifications.Count);
        }

        return Result<int>.Success(newNotifications.Count);
    }

    public async Task<Result<NotificationSettingsDto>> GetSettingsAsync(CancellationToken ct = default)
    {
        var settings = await db.SystemSettings
            .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, ct)
            ?? SystemSetting.CreateDefault(dateTimeProvider.UtcNow.Year);

        return Result<NotificationSettingsDto>.Success(new NotificationSettingsDto(
            settings.EnableInventoryNotifications,
            settings.EnableCustomerFinancialNotifications,
            settings.EnableSupplierFinancialNotifications,
            settings.EnableBackupNotifications,
            settings.NotifyStockBelowMinimum,
            settings.NotifyStockZero,
            settings.NotifyProductNearExpiration,
            settings.NotifyProductExpired,
            settings.DefaultMinimumStockThreshold,
            settings.ExpiryWarningDays,
            settings.NotifyCustomerPaymentOverdue,
            settings.NotifyCustomerPaymentDueSoon,
            settings.NotifyCustomerCreditLimitWarning,
            settings.CustomerPaymentDueSoonDays,
            settings.NotifySupplierPaymentDue,
            settings.NotifySupplierPayableReminder,
            settings.SupplierPaymentDueSoonDays,
            settings.NotifyBackupReminder,
            settings.BackupReminderDays,
            settings.LastBackupAtUtc,
            settings.NotificationRefreshMinutes));
    }

    public async Task<Result<NotificationSettingsDto>> UpdateSettingsAsync(
        UpdateNotificationSettingsRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<NotificationSettingsDto>(Permissions.SystemAdmin.SettingsManage) is { } authError)
            return authError;

        var validationResult = await settingsValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
            return Result<NotificationSettingsDto>.Failure(
                validationResult.Errors.First().PropertyName,
                validationResult.Errors.First().ErrorMessage,
                ErrorType.Validation);

        var settings = await db.SystemSettings
            .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, ct);

        if (settings == null)
        {
            settings = SystemSetting.CreateDefault(dateTimeProvider.UtcNow.Year);
            db.SystemSettings.Add(settings);
        }

        settings.EnableInventoryNotifications = request.EnableInventoryNotifications;
        settings.EnableCustomerFinancialNotifications = request.EnableCustomerFinancialNotifications;
        settings.EnableSupplierFinancialNotifications = request.EnableSupplierFinancialNotifications;
        settings.EnableBackupNotifications = request.EnableBackupNotifications;

        settings.NotifyStockBelowMinimum = request.NotifyStockBelowMinimum;
        settings.NotifyStockZero = request.NotifyStockZero;
        settings.NotifyProductNearExpiration = request.NotifyProductNearExpiration;
        settings.NotifyProductExpired = request.NotifyProductExpired;
        settings.DefaultMinimumStockThreshold = request.DefaultMinimumStockThreshold;
        settings.ExpiryWarningDays = request.ExpiryWarningDays;

        settings.NotifyCustomerPaymentOverdue = request.NotifyCustomerPaymentOverdue;
        settings.NotifyCustomerPaymentDueSoon = request.NotifyCustomerPaymentDueSoon;
        settings.NotifyCustomerCreditLimitWarning = request.NotifyCustomerCreditLimitWarning;
        settings.CustomerPaymentDueSoonDays = request.CustomerPaymentDueSoonDays;

        settings.NotifySupplierPaymentDue = request.NotifySupplierPaymentDue;
        settings.NotifySupplierPayableReminder = request.NotifySupplierPayableReminder;
        settings.SupplierPaymentDueSoonDays = request.SupplierPaymentDueSoonDays;

        settings.NotifyBackupReminder = request.NotifyBackupReminder;
        settings.BackupReminderDays = request.BackupReminderDays;

        settings.NotificationRefreshMinutes = request.NotificationRefreshMinutes;

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Notification settings updated successfully by user {User}", currentUser.Username);
        return await GetSettingsAsync(ct);
    }

    private IQueryable<AppNotification> BuildBaseVisibleQuery(int currentUserId)
    {
        var query = db.Notifications.AsNoTracking().Where(n => !n.IsDismissed);

        // 1. Warehouse Access Isolation: Notifications must not expose another warehouse's data to unauthorized users
        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedWarehouseIds = currentUser.AllowedWarehouseIds;
            query = query.Where(n => n.WarehouseId == null || allowedWarehouseIds.Contains(n.WarehouseId.Value));
        }

        // 2. Permission Isolation: Notifications must respect user permissions
        if (!currentUser.IsAdmin)
        {
            var permittedCodes = new List<string>();
            if (currentUser.HasPermission(Permissions.Inventory.View)) permittedCodes.Add(Permissions.Inventory.View);
            if (currentUser.HasPermission(Permissions.Sales.View)) permittedCodes.Add(Permissions.Sales.View);
            if (currentUser.HasPermission(Permissions.Purchasing.View)) permittedCodes.Add(Permissions.Purchasing.View);
            if (currentUser.HasPermission(Permissions.SystemAdmin.BackupManage)) permittedCodes.Add(Permissions.SystemAdmin.BackupManage);

            query = query.Where(n => n.RequiredPermission == null || permittedCodes.Contains(n.RequiredPermission));
        }

        // 3. User Target Isolation
        query = query.Where(n => n.TargetUserId == null || n.TargetUserId == currentUserId);

        return query;
    }
}
