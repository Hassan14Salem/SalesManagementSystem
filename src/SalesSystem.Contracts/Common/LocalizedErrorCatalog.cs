using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace SalesSystem.Contracts.Common;

/// <summary>
/// Central bilingual (English + Arabic) catalog of all user-facing error codes in SalesManagementSystem.
/// Every error code returned by the API, Application services, Domain handlers, or WPF desktop bridge
/// must be registered here with both English and Arabic text.
/// </summary>
public static partial class LocalizedErrorCatalog
{
    public sealed record Entry(string En, string Ar);

    [GeneratedRegex(@"'([^']+)'")]
    private static partial Regex SingleQuotedValueRegex();

    public static readonly IReadOnlyDictionary<string, Entry> Entries =
        new ReadOnlyDictionary<string, Entry>(new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase)
        {
            // Geography
            ["Area.Duplicate"] = new("An area with the same name already exists in this city.", "توجد منطقة بنفس الاسم بالفعل في هذه المدينة."),
            ["Area.InUse"] = new("Cannot delete an area linked to customers or suppliers. Deactivate it instead.", "لا يمكن حذف منطقة مرتبطة بعملاء أو موردين. يمكنك تعطيلها بدلاً من ذلك."),
            ["Area.NotFound"] = new("Area not found.", "المنطقة غير موجودة."),
            ["City.Duplicate"] = new("A city with the same name already exists in this country.", "توجد مدينة بنفس الاسم بالفعل في هذه الدولة."),
            ["City.InUse"] = new("Cannot delete a city that has linked areas. Deactivate it instead.", "لا يمكن حذف مدينة مرتبطة بمناطق. يمكنك تعطيلها بدلاً من ذلك."),
            ["City.NotFound"] = new("Selected city does not exist.", "المدينة المحددة غير موجودة."),
            ["Country.Duplicate"] = new("A country with the same name already exists.", "توجد دولة بنفس الاسم بالفعل."),
            ["Country.InUse"] = new("Cannot delete a country that has linked cities. Deactivate it instead.", "لا يمكن حذف دولة مرتبطة بمدن. يمكنك تعطيلها بدلاً من ذلك."),
            ["Country.NotFound"] = new("Selected country does not exist.", "الدولة المحددة غير موجودة."),

            // Auth & Security
            ["Auth.Forbidden"] = new("You do not have the required permission ({0}).", "ليس لديك الصلاحية المطلوبة ({0})."),
            ["Auth.InvalidCredentials"] = new("Invalid username or password.", "اسم المستخدم أو كلمة المرور غير صحيحة."),
            ["Auth.InvalidRefreshToken"] = new("Session expired or refresh token is invalid.", "انتهت الجلسة أو رمز التحديث غير صالح."),
            ["Auth.SessionRevoked"] = new("User account or role is inactive.", "حساب المستخدم أو الدور الوظيفي غير نشط."),
            ["Auth.Unauthorized"] = new("Authentication is required.", "يجب تسجيل الدخول أولاً."),
            ["Auth.UserInactive"] = new("User account or assigned role is inactive.", "حساب المستخدم أو الدور المعيّن له غير نشط."),
            ["Auth.UserNotFound"] = new("Authenticated user not found.", "المستخدم المسجّل غير موجود."),
            ["Auth.WarehouseForbidden"] = new("Access to this warehouse is forbidden.", "غير مسموح لك بالوصول إلى هذا المخزن."),

            // Backup & Restore
            ["Backup.DirectoryCreationFailed"] = new("Could not prepare the backup directory.", "تعذر تجهيز مجلد النسخ الاحتياطي."),
            ["Backup.ExecutionFailed"] = new("Backup execution failed. Please contact the administrator with the reference number.", "فشل تنفيذ النسخ الاحتياطي. يرجى التواصل مع مسؤول النظام بالرقم المرجعي."),
            ["Backup.FileNotFound"] = new("The requested backup file was not found.", "ملف النسخة الاحتياطية المطلوب غير موجود."),
            ["Backup.InvalidConfirmation"] = new("Confirmation text must be exactly 'RESTORE' to proceed.", "يجب كتابة كلمة 'RESTORE' بالضبط لتأكيد الاستعادة."),
            ["Backup.InvalidExtension"] = new("Backup file must have the '{0}' extension.", "يجب أن يكون امتداد ملف النسخة الاحتياطية '{0}'."),
            ["Backup.InvalidPath"] = new("Destination path is not allowed.", "المسار المحدد غير مسموح به."),
            ["Backup.InvalidRoot"] = new("Configured backup root path is invalid.", "مسار مجلد النسخ الاحتياطي المُعد غير صالح."),
            ["Backup.OperationInProgress"] = new("Another backup or restore operation is already in progress. Please try again later.", "توجد عملية نسخ احتياطي أو استعادة أخرى قيد التنفيذ حالياً. يرجى المحاولة لاحقاً."),
            ["Backup.PathOutsideRoot"] = new("Destination path must reside inside the approved backup directory.", "يجب أن يكون المسار داخل مجلد النسخ الاحتياطي المعتمد."),
            ["Backup.RestoreFailed"] = new("Database restore failed. Please contact the administrator with the reference number.", "فشلت استعادة قاعدة البيانات. يرجى التواصل مع مسؤول النظام بالرقم المرجعي."),
            ["Backup.SymlinkNotAllowed"] = new("Destination path cannot contain symbolic links or reparse points.", "لا يُسمح باحتواء المسار على روابط رمزية."),
            ["Backup.VerificationFailed"] = new("Backup completed but verification failed.", "اكتمل النسخ الاحتياطي لكن فشل التحقق من سلامته."),

            // Bank Account
            ["BankAccount.Inactive"] = new("Selected bank account is inactive.", "الحساب البنكي المحدد غير نشط."),
            ["BankAccount.NotFound"] = new("Selected bank account was not found.", "الحساب البنكي المحدد غير موجود."),

            // Catalog (Batches, Categories, Products, Units)
            ["Batch.Duplicate"] = new("Batch '{0}' already exists for this product.", "التشغيلة '{0}' موجودة بالفعل لهذا الصنف."),
            ["Batch.HasTransactions"] = new("Cannot delete a batch with stock transactions. Deactivate it instead.", "لا يمكن حذف تشغيلة لها حركات مخزنية. يمكنك تعطيلها بدلاً من ذلك."),
            ["Batch.NotFound"] = new("Product batch not found.", "تشغيلة الصنف غير موجودة."),
            ["Category.Duplicate"] = new("A category with the same name already exists.", "يوجد تصنيف بنفس الاسم بالفعل."),
            ["Category.InUse"] = new("Cannot delete a category linked to products. Deactivate it instead.", "لا يمكن حذف تصنيف مرتبط بأصناف. يمكنك تعطيله بدلاً من ذلك."),
            ["Category.NotFound"] = new("Product category not found.", "تصنيف الصنف غير موجود."),
            ["Product.DuplicateCode"] = new("Product code '{0}' already exists.", "كود الصنف '{0}' موجود بالفعل."),
            ["Product.HasBatches"] = new("Cannot delete a product that has batches. Deactivate it instead.", "لا يمكن حذف صنف له تشغيلات. يمكنك تعطيله بدلاً من ذلك."),
            ["Product.HasTransactions"] = new("Cannot delete a product with stock or invoice transactions. Deactivate it instead.", "لا يمكن حذف صنف له حركات مخزنية أو فواتير. يمكنك تعطيله بدلاً من ذلك."),
            ["Product.NotFound"] = new("Selected product does not exist.", "الصنف المحدد غير موجود."),
            ["Unit.Duplicate"] = new("A unit with the same name already exists.", "توجد وحدة قياس بنفس الاسم بالفعل."),
            ["Unit.InUse"] = new("Cannot delete a unit linked to products. Deactivate it instead.", "لا يمكن حذف وحدة مرتبطة بأصناف. يمكنك تعطيلها بدلاً من ذلك."),
            ["Unit.NotFound"] = new("One or more selected units do not exist.", "واحدة أو أكثر من الوحدات المحددة غير موجودة."),

            // Desktop Bridge & HTTP
            ["Bridge.Error"] = new("Unable to communicate with the application server. Verify network connectivity.", "تعذر الاتصال بخادم النظام. يرجى التحقق من الشبكة."),
            ["Bridge.ForbiddenPath"] = new("Invalid API route.", "مسار الطلب غير مسموح به."),
            ["Bridge.InvalidRequest"] = new("HTTP method and path are required.", "طريقة الطلب والمسار مطلوبان."),
            ["Bridge.Unavailable"] = new("Desktop host bridge is unavailable.", "واجهة الاتصال بالتطبيق غير متاحة حالياً."),
            ["Bridge.UnknownType"] = new("Unsupported bridge operation.", "عملية غير مدعومة."),
            ["Api.Error"] = new("Request failed.", "فشل تنفيذ الطلب."),
            ["Http.Error"] = new("The server could not process the request.", "تعذر على الخادم معالجة الطلب."),
            ["Export.Failed"] = new("Export failed. Please try again.", "فشل تصدير الملف. يرجى المحاولة مرة أخرى."),

            // General / Concurrency / Database / Server
            ["Concurrency.Conflict"] = new("This record was modified by another user. Please refresh and try again.", "تم تعديل هذا السجل بواسطة مستخدم آخر. يرجى تحديث الصفحة والمحاولة مرة أخرى."),
            ["Database.ConstraintViolation"] = new("The operation conflicts with existing data or constraints.", "تتعارض هذه العملية مع بيانات موجودة أو قيود النظام."),
            ["Domain.RuleViolation"] = new("This operation violates a business rule.", "تخالف هذه العملية أحد قواعد العمل."),
            ["NotFound"] = new("The requested record was not found.", "السجل المطلوب غير موجود."),
            ["Server.UnexpectedError"] = new("An unexpected error occurred. Please contact support with reference number: {0}.", "حدث خطأ غير متوقع. يرجى التواصل مع الدعم الفني وتزويدهم بالرقم المرجعي: {0}."),

            // Historical Fractional Stock Correction
            ["Correction.AlreadyCorrected"] = new("Stock balance is already a whole number.", "رصيد المخزون عدد صحيح بالفعل."),
            ["Correction.DomainRuleViolation"] = new("The stock correction violates a business rule.", "تصحيح المخزون يخالف أحد قواعد العمل."),
            ["Correction.AlreadyExecuted"] = new("This historical stock correction has already been executed.", "تم تنفيذ تصحيح الرصيد التاريخي هذا بالفعل."),
            ["Correction.AverageCostMismatch"] = new("Warehouse average cost differs from company average cost for product '{0}'.", "متوسط تكلفة المخزن يختلف عن متوسط تكلفة الشركة للصنف '{0}'."),
            ["Correction.BalanceNotFound"] = new("Stock balance record for product '{0}' was not found.", "سجل رصيد المخزون للصنف '{0}' غير موجود."),
            ["Correction.CostRecordNotFound"] = new("Missing cost synchronization record for product '{0}'.", "سجل مزامنة التكلفة مفقود للصنف '{0}'."),
            ["Correction.CostSyncMismatch"] = new("Cost synchronization mismatch for product '{0}'.", "عدم تطابق في مزامنة التكلفة للصنف '{0}'."),
            ["Correction.InvalidReason"] = new("A valid remediation reason (1-300 characters) is required.", "يجب إدخال سبب صحيح للمعالجة (من 1 إلى 300 حرف)."),
            ["Correction.ProductNotFound"] = new("Product '{0}' was not found.", "الصنف '{0}' غير موجود."),
            ["Correction.UnexpectedBalance"] = new("Unexpected stock balance found for product '{0}'.", "تم العثور على رصيد مخزون غير متوقع للصنف '{0}'."),
            ["Correction.WarehouseMismatch"] = new("Warehouse code mismatch.", "عدم تطابق في كود المخزن."),
            ["Correction.WarehouseNotFound"] = new("Warehouse was not found.", "المخزن غير موجود."),

            // Customers & Suppliers
            ["Customer.DuplicateCode"] = new("Customer code '{0}' already exists.", "كود العميل '{0}' موجود بالفعل."),
            ["Customer.HasTransactions"] = new("Cannot delete a customer with transactions. Deactivate instead.", "لا يمكن حذف عميل له حركات. يمكنك تعطيله بدلاً من ذلك."),
            ["Customer.NotFound"] = new("Customer not found.", "العميل غير موجود."),
            ["Supplier.DuplicateCode"] = new("Supplier code '{0}' already exists.", "كود المورد '{0}' موجود بالفعل."),
            ["Supplier.HasTransactions"] = new("Cannot delete a supplier with transactions. Deactivate instead.", "لا يمكن حذف مورد له حركات. يمكنك تعطيله بدلاً من ذلك."),
            ["Supplier.NotFound"] = new("Supplier not found.", "المورد غير موجود."),

            // Document Numbering
            ["DocumentNumbering.ConcurrencyExhausted"] = new("Could not generate a unique document number. Please try again.", "تعذر إنشاء رقم مستند فريد. يرجى المحاولة مرة أخرى."),
            ["DocumentNumbering.DuplicateNumber"] = new("Document number '{0}' already exists.", "رقم المستند '{0}' موجود بالفعل."),

            // Employees
            ["Employee.DuplicateCode"] = new("Employee code '{0}' already exists.", "كود الموظف '{0}' موجود بالفعل."),
            ["Employee.HasVehicleAssignments"] = new("Cannot delete an employee assigned to vehicles. Deactivate the employee instead.", "لا يمكن حذف موظف مرتبط بسيارات. يمكنك تعطيله بدلاً من ذلك."),
            ["Employee.Inactive"] = new("Employee is inactive.", "الموظف غير نشط."),
            ["Employee.NotFound"] = new("Employee not found.", "الموظف غير موجود."),

            // Expenses
            ["Expense.BankRequired"] = new("Bank account is required when payment account type is Bank Account.", "يجب اختيار حساب بنكي عند اختيار الدفع من حساب بنكي."),
            ["Expense.DomainError"] = new("The expense operation violates a business rule.", "عملية المصروف تخالف أحد قواعد العمل."),
            ["Expense.CancelReasonRequired"] = new("Cancellation reason is required.", "يجب إدخال سبب الإلغاء."),
            ["Expense.DuplicateNumber"] = new("Expense number '{0}' already exists.", "رقم المصروف '{0}' موجود بالفعل."),
            ["Expense.Immutable"] = new("Expense '{0}' cannot be modified in its current status.", "لا يمكن تعديل المصروف '{0}' في حالته الحالية."),
            ["Expense.InvalidStatusTransition"] = new("Expense '{0}' cannot be approved in its current status.", "لا يمكن اعتماد المصروف '{0}' في حالته الحالية."),
            ["Expense.NotFound"] = new("Expense not found.", "المصروف غير موجود."),
            ["ExpenseCategory.Duplicate"] = new("An expense category with the same code or name already exists.", "يوجد بند مصروفات بنفس الكود أو الاسم بالفعل."),
            ["ExpenseCategory.InUse"] = new("Expense category '{0}' is linked to existing expenses and cannot be deleted. Deactivate it instead.", "بند المصروفات '{0}' مرتبط بمصروفات حالية ولا يمكن حذفه. يمكنك تعطيله بدلاً من ذلك."),
            ["ExpenseCategory.Inactive"] = new("Selected expense category is inactive.", "بند المصروفات المحدد غير نشط."),
            ["ExpenseCategory.NotFound"] = new("Expense category not found.", "بند المصروفات غير موجود."),

            // Financial
            ["Financial.BankAccountInUse"] = new("Bank account '{0}' has historical transactions and cannot be deleted. Deactivate it instead.", "الحساب البنكي '{0}' له حركات سابقة ولا يمكن حذفه. يمكنك تعطيله بدلاً من ذلك."),
            ["Financial.BankAccountNotFound"] = new("Bank account not found.", "الحساب البنكي غير موجود."),
            ["Financial.BankAccountRequired"] = new("A valid registered bank account must be selected.", "يجب اختيار حساب بنكي مسجل وصحيح."),
            ["Financial.CancelReasonRequired"] = new("Cancellation reason is required.", "يجب إدخال سبب الإلغاء."),
            ["Financial.DomainError"] = new("The financial operation violates a business rule.", "العملية المالية تخالف أحد قواعد العمل."),
            ["Financial.CollectionExceedsInvoiceRemaining"] = new("Collection amount exceeds the remaining balance on invoice '{0}'.", "مبلغ التحصيل يتجاوز المبلغ المتبقي على الفاتورة '{0}'."),
            ["Financial.CollectionExceedsReceivable"] = new("Collection amount exceeds the customer receivable balance.", "مبلغ التحصيل يتجاوز رصيد المديونية المستحق على العميل."),
            ["Financial.DuplicateBankAccount"] = new("A bank account with code '{0}' already exists.", "يوجد حساب بنكي بنفس الكود '{0}' أو رقم الحساب بالفعل."),
            ["Financial.DuplicatePosting"] = new("Duplicate financial posting detected.", "تم اكتشاف ترحيل مالي مكرر."),
            ["Financial.DuplicateVoucherNumber"] = new("Voucher number '{0}' already exists.", "رقم السند '{0}' موجود بالفعل."),
            ["Financial.InactiveBankAccount"] = new("Bank account '{0}' is inactive.", "الحساب البنكي '{0}' غير نشط."),
            ["Financial.InvalidAmount"] = new("Financial movement amount must be positive.", "يجب أن يكون مبلغ الحركة المالية أكبر من صفر."),
            ["Financial.InvalidBankAccount"] = new("Selected bank account was not found or is inactive.", "الحساب البنكي المحدد غير موجود أو غير نشط."),
            ["Financial.InvalidCustomer"] = new("Selected customer was not found.", "العميل المحدد غير موجود."),
            ["Financial.InvalidDestinationBank"] = new("Destination bank account was not found or is inactive.", "الحساب البنكي المحوَّل إليه غير موجود أو غير نشط."),
            ["Financial.InvalidEmployee"] = new("Selected employee was not found or is inactive.", "الموظف المحدد غير موجود أو غير نشط."),
            ["Financial.InvalidSalesInvoice"] = new("Linked sales invoice is invalid or does not belong to the selected customer.", "فاتورة المبيعات المرتبطة غير صالحة أو لا تخص العميل المحدد."),
            ["Financial.InvalidSalesRepresentative"] = new("Selected sales representative was not found or is inactive.", "مندوب المبيعات المحدد غير موجود أو غير نشط."),
            ["Financial.InvalidStatusTransition"] = new("Financial voucher '{0}' cannot be approved in its current status.", "لا يمكن اعتماد السند المالي '{0}' في حالته الحالية."),
            ["Financial.InvalidSupplier"] = new("Selected supplier was not found.", "المورد المحدد غير موجود."),
            ["Financial.RefundExceedsCustomerPayable"] = new("Refund amount exceeds customer refundable balance.", "مبلغ الاسترداد يتجاوز الرصيد القابل للرد للعميل."),
            ["Financial.RefundExceedsSupplierReceivable"] = new("Supplier refund exceeds supplier refund receivable.", "مبلغ الاسترداد من المورد يتجاوز الرصيد المستحق استرداده."),
            ["Financial.VoucherImmutable"] = new("Financial voucher '{0}' cannot be deleted. Cancel via reversal instead.", "لا يمكن حذف السند المالي '{0}'. استخدم الإلغاء بالعكس المحاسبي بدلاً من ذلك."),
            ["Financial.VoucherNotFound"] = new("Financial voucher not found.", "السند المالي غير موجود."),

            // Financial Period
            ["FinancialPeriod.AlreadyClosed"] = new("Financial period is already closed.", "الفترة المالية مغلقة بالفعل."),
            ["FinancialPeriod.InvalidConfirmation"] = new("Confirmation text must be exactly 'CLOSE' to close the period.", "يجب كتابة كلمة 'CLOSE' بالضبط لتأكيد إغلاق الفترة المالية."),
            ["FinancialPeriod.NotFound"] = new("Financial period was not found.", "الفترة المالية غير موجودة."),
            ["FinancialPeriod.PendingDocumentsExist"] = new("Cannot close the financial year while unapproved draft documents exist. Please approve, cancel, or settle them first.", "لا يمكن إغلاق السنة المالية لوجود مستندات مسودة غير معتمدة. يرجى اعتمادها أو إلغاؤها أو تسويتها أولاً."),

            // Import
            ["Import.CommitFailed"] = new("Failed to commit imported data. Please review the file and try again.", "فشل حفظ البيانات المستوردة. يرجى مراجعة الملف والمحاولة مرة أخرى."),
            ["Import.EmptyFile"] = new("The provided Excel file has no worksheets.", "ملف Excel المرفق لا يحتوي على أي أوراق عمل."),
            ["Import.EmptySheet"] = new("The uploaded sheet does not contain any data rows.", "ورقة العمل المرفقة لا تحتوي على أي صفوف بيانات."),
            ["Import.InvalidContent"] = new("Invalid Excel file content.", "محتوى ملف Excel غير صالح."),
            ["Import.InvalidExtension"] = new("Only .xlsx files are supported.", "يُدعم استيراد ملفات .xlsx فقط."),
            ["Import.InvalidFormat"] = new("Could not read the Excel file. Please verify the file format.", "تعذرت قراءة ملف Excel. يرجى التأكد من سلامة صيغة الملف."),
            ["Import.NoColumns"] = new("No column headers found in row 1.", "لم يتم العثور على عناوين أعمدة في الصف الأول."),
            ["Import.NoFile"] = new("Please select an Excel (.xlsx) file to upload.", "يرجى اختيار ملف Excel (.xlsx) لرفعه."),
            ["Import.NoHeaders"] = new("No column headers detected in the first row.", "لم يتم اكتشاف عناوين أعمدة في الصف الأول."),
            ["Import.UnsupportedType"] = new("Unsupported import type.", "نوع الاستيراد غير مدعوم."),

            // Inventory
            ["Inventory.AlreadyReversed"] = new("This document has already been reversed.", "تم عكس هذا المستند بالفعل."),
            ["Inventory.BatchExpired"] = new("Cannot issue or sell expired batch '{0}'.", "لا يمكن صرف أو بيع التشغيلة المنتهية الصلاحية '{0}'."),
            ["Inventory.CannotReverseConsumedStock"] = new("Cannot reverse this document because part of the stock has already been consumed.", "لا يمكن إلغاء هذا المستند لأن جزءاً من الكمية تم صرفه بالفعل."),
            ["Inventory.DocumentImmutable"] = new("Document '{0}' cannot be edited in its current status. Use cancellation/reversal for approved documents.", "لا يمكن تعديل المستند '{0}' في حالته الحالية. استخدم الإلغاء بالعكس للمستندات المعتمدة."),
            ["Inventory.DocumentNotFound"] = new("Inventory document not found.", "مستند المخزون غير موجود."),
            ["Inventory.DocumentNumberGenerationFailed"] = new("Unable to generate a unique document number.", "تعذر إنشاء رقم مستند فريد."),
            ["Inventory.DuplicateDocumentNumber"] = new("Document number '{0}' already exists.", "رقم المستند '{0}' موجود بالفعل."),
            ["Inventory.DuplicatePosting"] = new("Duplicate stock posting detected.", "تم اكتشاف ترحيل مخزني مكرر."),
            ["Inventory.FractionalQuantity"] = new("Product quantities must be whole numbers (integers). Fractional quantities are not permitted.", "يجب أن تكون كميات الأصناف أعداداً صحيحة بدون كسور."),
            ["Inventory.InsufficientStock"] = new("Insufficient stock in the selected warehouse.", "الرصيد المتاح في المخزن المحدد غير كافٍ."),
            ["Inventory.InvalidBatch"] = new("Selected batch is invalid, inactive, or does not belong to product '{0}'.", "التشغيلة المحددة غير صالحة أو غير نشطة أو لا تخص الصنف '{0}'."),
            ["Inventory.InvalidCancellation"] = new("Only Approved documents can be cancelled via reversal.", "يمكن إلغاء المستندات المعتمدة فقط عن طريق العكس."),
            ["Inventory.InvalidCost"] = new("Unit cost cannot be negative.", "لا يمكن أن تكون تكلفة الوحدة سالبة."),
            ["Inventory.InvalidProduct"] = new("Selected product was not found or is inactive.", "الصنف المحدد غير موجود أو غير نشط."),
            ["Inventory.InvalidQuantity"] = new("Quantity must be greater than zero.", "يجب أن تكون الكمية أكبر من صفر."),
            ["Inventory.InvalidStatus"] = new("Only Draft documents can be approved.", "يمكن اعتماد المستندات المسودة فقط."),
            ["Inventory.InvalidStatusAdjustment"] = new("Each status adjustment line requires a target stock status different from the source status.", "يجب أن تختلف حالة المخزون الجديدة عن الحالية في كل سطر."),
            ["Inventory.InvalidStatusChange"] = new("Source and target stock statuses must differ.", "يجب أن تختلف حالة المخزون المصدر عن الهدف."),
            ["Inventory.InvalidTransfer"] = new("A valid different destination warehouse is required for warehouse transfers.", "يجب اختيار مخزن مستلِم مختلف وصحيح للتحويل."),
            ["Inventory.InvalidTransferDirection"] = new("Warehouse transfers are supported only between the Main Warehouse and a Sub-Warehouse.", "التحويلات المخزنية مدعومة فقط بين المخزن الرئيسي والمخازن الفرعية."),
            ["Inventory.InvalidUnit"] = new("Selected unit is invalid or not assigned to this product.", "وحدة القياس المحددة غير صالحة أو غير مرتبطة بهذا الصنف."),
            ["Inventory.InvalidWarehouse"] = new("Source warehouse was not found or is inactive.", "المخزن المصدر غير موجود أو غير نشط."),
            ["Inventory.NoMovementsToReverse"] = new("No posted stock movements were found for this document.", "لم يتم العثور على حركات مخزنية مرحّلة لهذا المستند."),
            ["Inventory.ReceiptMainOnly"] = new("Goods Receipt is only permitted for the Main Warehouse.", "إذن الاستلام مسموح للمخزن الرئيسي فقط."),
            ["Inventory.ReturnReasonRequired"] = new("A return reason must be recorded when transferring goods from a sub-warehouse back to the Main Warehouse.", "يجب تسجيل سبب الإرجاع عند التحويل من مخزن فرعي إلى المخزن الرئيسي."),

            // Notifications
            ["Notification.NotFound"] = new("Notification was not found or access is denied.", "الإشعار غير موجود أو غير مسموح بالوصول إليه."),

            // Opening Balances
            ["OpeningBalance.BankNotFound"] = new("Bank account was not found or is inactive.", "الحساب البنكي غير موجود أو غير نشط."),
            ["OpeningBalance.CustomerNotFound"] = new("Customer was not found or is inactive.", "العميل غير موجود أو غير نشط."),
            ["OpeningBalance.InvalidType"] = new("Invalid opening balance type.", "نوع الرصيد الافتتاحي غير صحيح."),
            ["OpeningBalance.SupplierNotFound"] = new("Supplier was not found or is inactive.", "المورد غير موجود أو غير نشط."),
            ["OpeningBalance.WarehouseNotFound"] = new("Warehouse was not found or is inactive.", "المخزن غير موجود أو غير نشط."),

            // Purchasing
            ["Purchasing.AutoPaymentManagedByInvoice"] = new("Payments auto-generated from an invoice cannot be deleted directly.", "لا يمكن حذف المدفوعات المُنشأة تلقائياً مع الفاتورة بشكل مباشر."),
            ["Purchasing.CalculationError"] = new("Unable to calculate purchase invoice totals. Please check quantities, prices, and discounts.", "تعذر حساب إجماليات فاتورة المشتريات. يرجى مراجعة الكميات والأسعار والخصومات."),
            ["Purchasing.InvalidState"] = new("This purchasing document cannot perform the requested action in its current status.", "لا يمكن تنفيذ هذا الإجراء على مستند المشتريات في حالته الحالية."),
            ["Purchasing.InvalidUnit"] = new("Selected unit is invalid or not assigned to this product.", "وحدة القياس المحددة غير صالحة أو غير مرتبطة بهذا الصنف."),
            ["Purchasing.CancellationReasonRequired"] = new("Cancellation reason is required.", "يجب إدخال سبب الإلغاء."),
            ["Purchasing.DuplicateInvoiceNumber"] = new("Purchase invoice number '{0}' already exists.", "رقم فاتورة المشتريات '{0}' موجود بالفعل."),
            ["Purchasing.DuplicatePaymentNumber"] = new("Payment number '{0}' already exists.", "رقم دفعة المورد '{0}' موجود بالفعل."),
            ["Purchasing.DuplicateReturnNumber"] = new("Purchase return number '{0}' already exists.", "رقم مرتجع المشتريات '{0}' موجود بالفعل."),
            ["Purchasing.DuplicateSupplierLedgerPosting"] = new("Duplicate supplier ledger posting detected.", "تم اكتشاف ترحيل مكرر في حساب المورد."),
            ["Purchasing.HasActiveReturns"] = new("Cannot cancel a purchase invoice that has existing purchase returns. Cancel or delete those returns first.", "لا يمكن إلغاء فاتورة مشتريات لها مرتجعات. يرجى إلغاء أو حذف المرتجعات أولاً."),
            ["Purchasing.HasLinkedPayments"] = new("Cannot cancel a purchase invoice that has active standalone supplier payments. Cancel or delete those payments first.", "لا يمكن إلغاء فاتورة مشتريات مرتبطة بمدفوعات موردين نشطة. يرجى إلغاء أو حذف المدفوعات أولاً."),
            ["Purchasing.InvalidBatch"] = new("Selected batch is invalid, inactive, or does not belong to product '{0}'.", "التشغيلة المحددة غير صالحة أو غير نشطة أو لا تخص الصنف '{0}'."),
            ["Purchasing.InvalidInvoiceLine"] = new("Purchase invoice line does not belong to invoice '{0}'.", "بند فاتورة المشتريات لا يخص الفاتورة '{0}'."),
            ["Purchasing.InvalidProduct"] = new("Selected product was not found or is inactive.", "الصنف المحدد غير موجود أو غير نشط."),
            ["Purchasing.InvalidStatusTransition"] = new("Purchase invoice '{0}' cannot be approved in its current status.", "لا يمكن اعتماد فاتورة المشتريات '{0}' في حالتها الحالية."),
            ["Purchasing.InvalidSupplier"] = new("Selected supplier was not found or is inactive.", "المورد المحدد غير موجود أو غير نشط."),
            ["Purchasing.InvalidWarehouse"] = new("Selected warehouse was not found or is inactive.", "المخزن المحدد غير موجود أو غير نشط."),
            ["Purchasing.InvoiceImmutable"] = new("Purchase invoice '{0}' cannot be modified in its current status.", "لا يمكن تعديل فاتورة المشتريات '{0}' في حالتها الحالية."),
            ["Purchasing.InvoiceNotApproved"] = new("Purchase returns can only be created for Approved purchase invoices.", "يمكن إنشاء مرتجعات المشتريات لفواتير المشتريات المعتمدة فقط."),
            ["Purchasing.InvoiceNotFound"] = new("Purchase invoice not found.", "فاتورة المشتريات غير موجودة."),
            ["Purchasing.MainWarehouseOnly"] = new("Purchase invoices must receive into the Main Warehouse.", "يجب أن يكون الاستلام في فواتير المشتريات إلى المخزن الرئيسي فقط."),
            ["Purchasing.NegativePayableNotAllowed"] = new("Operation would reduce supplier payable below zero.", "ستؤدي هذه العملية إلى جعل رصيد المورد أقل من صفر."),
            ["Purchasing.NegativeRefundReceivableNotAllowed"] = new("Operation would reduce supplier refund receivable below zero.", "ستؤدي هذه العملية إلى جعل رصيد الاسترداد من المورد أقل من صفر."),
            ["Purchasing.NumberGenerationFailed"] = new("Unable to generate a unique purchase invoice number.", "تعذر إنشاء رقم فريد لفاتورة المشتريات."),
            ["Purchasing.OverpaymentNotAllowed"] = new("Payment amount exceeds the remaining balance on the invoice.", "مبلغ الدفعة يتجاوز المبلغ المتبقي على الفاتورة."),
            ["Purchasing.PaymentImmutable"] = new("Supplier payment '{0}' cannot be deleted. Cancel via reversal instead.", "لا يمكن حذف دفعة المورد '{0}'. استخدم الإلغاء بالعكس بدلاً من ذلك."),
            ["Purchasing.PaymentNotFound"] = new("Supplier payment not found.", "دفعة المورد غير موجودة."),
            ["Purchasing.ReturnImmutable"] = new("Purchase return '{0}' cannot be deleted. Cancel via reversal instead.", "لا يمكن حذف مرتجع المشتريات '{0}'. استخدم الإلغاء بالعكس بدلاً من ذلك."),
            ["Purchasing.ReturnNotFound"] = new("Purchase return not found.", "مرتجع المشتريات غير موجود."),
            ["Purchasing.ReturnQuantityExceeded"] = new("Return quantity exceeds the remaining returnable quantity.", "كمية المرتجع تتجاوز الكمية المتبقية القابلة للإرجاع."),
            ["Purchasing.SupplierMismatch"] = new("Invoice '{0}' does not belong to the selected supplier.", "الفاتورة '{0}' لا تخص المورد المحدد."),
            ["Purchasing.SupplierNotFound"] = new("Supplier not found.", "المورد غير موجود."),

            // Roles & Users
            ["Role.Duplicate"] = new("A role with the same name already exists.", "يوجد دور وظيفي بنفس الاسم بالفعل."),
            ["Role.InUse"] = new("Cannot delete a role assigned to users. Reassign or deactivate instead.", "لا يمكن حذف دور معيّن لمستخدمين. يرجى إعادة التعيين أو التعطيل بدلاً من ذلك."),
            ["Role.Invalid"] = new("Selected role does not exist or is inactive.", "الدور الوظيفي المحدد غير موجود أو غير نشط."),
            ["Role.NotFound"] = new("Role not found.", "الدور الوظيفي غير موجود."),
            ["Role.ProtectedAdmin"] = new("The built-in Admin role cannot be modified.", "لا يمكن تعديل دور مدير النظام الأساسي."),
            ["Role.SystemProtected"] = new("System roles cannot be deleted.", "لا يمكن حذف أدوار النظام الأساسية."),
            ["User.CannotDeactivateSelf"] = new("You cannot deactivate your own account.", "لا يمكنك تعطيل حسابك الشخصي."),
            ["User.CannotDeleteSelf"] = new("You cannot delete your own account.", "لا يمكنك حذف حسابك الشخصي."),
            ["User.DuplicateUsername"] = new("Username '{0}' already exists.", "اسم المستخدم '{0}' موجود بالفعل."),
            ["User.LastAdminProtected"] = new("Cannot deactivate or change the role of the last active Admin user.", "لا يمكن تعطيل أو تغيير دور آخر مدير نظام نشط."),
            ["User.LinkedToSalesRep"] = new("Cannot delete a user linked to a sales representative. Unlink or deactivate instead.", "لا يمكن حذف مستخدم مرتبط بمندوب مبيعات. يرجى فك الارتباط أو التعطيل بدلاً من ذلك."),
            ["User.NotFound"] = new("Linked user account does not exist.", "حساب المستخدم المرتبط غير موجود."),

            // Sales
            ["Sales.CancellationReasonRequired"] = new("Cancellation reason is required.", "يجب إدخال سبب الإلغاء."),
            ["Sales.CalculationError"] = new("Unable to calculate sales invoice totals. Please check quantities, prices, and discounts.", "تعذر حساب إجماليات فاتورة المبيعات. يرجى مراجعة الكميات والأسعار والخصومات."),
            ["Sales.InvalidState"] = new("This sales document cannot perform the requested action in its current status.", "لا يمكن تنفيذ هذا الإجراء على مستند المبيعات في حالته الحالية."),
            ["Sales.InvalidUnit"] = new("Selected unit is invalid or not assigned to this product.", "وحدة القياس المحددة غير صالحة أو غير مرتبطة بهذا الصنف."),
            ["Sales.CreditLimitExceeded"] = new("Credit amount exceeds the remaining available credit limit for customer '{0}'.", "مبلغ الآجل يتجاوز حد الائتمان المتاح للعميل '{0}'."),
            ["Sales.CustomerNotFound"] = new("Customer not found.", "العميل غير موجود."),
            ["Sales.DuplicateCustomerLedgerPosting"] = new("Duplicate customer ledger posting detected.", "تم اكتشاف ترحيل مكرر في حساب العميل."),
            ["Sales.DuplicateInvoiceNumber"] = new("Sales invoice number '{0}' already exists.", "رقم فاتورة المبيعات '{0}' موجود بالفعل."),
            ["Sales.DuplicateReturnNumber"] = new("Sales return number '{0}' already exists.", "رقم مرتجع المبيعات '{0}' موجود بالفعل."),
            ["Sales.HasActiveReturns"] = new("Cannot cancel a sales invoice that has existing sales returns. Cancel or delete those returns first.", "لا يمكن إلغاء فاتورة مبيعات لها مرتجعات. يرجى إلغاء أو حذف المرتجعات أولاً."),
            ["Sales.HasLinkedCollections"] = new("Cannot cancel a sales invoice that has active collection vouchers. Cancel or delete those collection vouchers first.", "لا يمكن إلغاء فاتورة مبيعات مرتبطة بسندات تحصيل نشطة. يرجى إلغاء أو حذف السندات أولاً."),
            ["Sales.InvalidBatch"] = new("Selected batch is invalid, inactive, or does not belong to product '{0}'.", "التشغيلة المحددة غير صالحة أو غير نشطة أو لا تخص الصنف '{0}'."),
            ["Sales.InvalidCustomer"] = new("Selected customer was not found or is inactive.", "العميل المحدد غير موجود أو غير نشط."),
            ["Sales.InvalidInvoiceLine"] = new("Sales invoice line does not belong to invoice '{0}'.", "بند فاتورة المبيعات لا يخص الفاتورة '{0}'."),
            ["Sales.InvalidProduct"] = new("Selected product was not found or is inactive.", "الصنف المحدد غير موجود أو غير نشط."),
            ["Sales.InvalidRepresentative"] = new("Selected sales representative was not found or is inactive.", "مندوب المبيعات المحدد غير موجود أو غير نشط."),
            ["Sales.InvalidStatusTransition"] = new("Sales invoice '{0}' cannot be approved in its current status.", "لا يمكن اعتماد فاتورة المبيعات '{0}' في حالتها الحالية."),
            ["Sales.InvalidWarehouse"] = new("Selected warehouse was not found or is inactive.", "المخزن المحدد غير موجود أو غير نشط."),
            ["Sales.InvoiceImmutable"] = new("Sales invoice '{0}' cannot be modified in its current status.", "لا يمكن تعديل فاتورة المبيعات '{0}' في حالتها الحالية."),
            ["Sales.InvoiceNotApproved"] = new("Sales returns can only be created for Approved sales invoices.", "يمكن إنشاء مرتجعات المبيعات لفواتير المبيعات المعتمدة فقط."),
            ["Sales.InvoiceNotFound"] = new("Sales invoice not found.", "فاتورة المبيعات غير موجودة."),
            ["Sales.NegativeReceivableNotAllowed"] = new("Operation would reduce customer receivable below zero.", "ستؤدي هذه العملية إلى جعل مديونية العميل أقل من صفر."),
            ["Sales.NegativeRefundPayableNotAllowed"] = new("Operation would reduce customer refund payable below zero.", "ستؤدي هذه العملية إلى جعل رصيد الاسترداد للعميل أقل من صفر."),
            ["Sales.NumberGenerationFailed"] = new("Unable to generate a unique sales invoice number.", "تعذر إنشاء رقم فريد لفاتورة المبيعات."),
            ["Sales.RepresentativeRequired"] = new("Sales representative is required for every sales invoice.", "يجب اختيار مندوب مبيعات لكل فاتورة مبيعات."),
            ["Sales.ReturnImmutable"] = new("Sales return '{0}' cannot be deleted. Cancel via reversal instead.", "لا يمكن حذف مرتجع المبيعات '{0}'. استخدم الإلغاء بالعكس بدلاً من ذلك."),
            ["Sales.ReturnNotFound"] = new("Sales return not found.", "مرتجع المبيعات غير موجود."),
            ["Sales.ReturnQuantityExceeded"] = new("Return quantity exceeds the remaining returnable quantity.", "كمية المرتجع تتجاوز الكمية المتبقية القابلة للإرجاع."),

            // Sales Representatives & Targets
            ["SalesRep.AlreadyLinked"] = new("Selected sales representative is already linked to another user.", "مندوب المبيعات المحدد مرتبط بمستخدم آخر بالفعل."),
            ["SalesRep.DuplicateCode"] = new("Sales representative code '{0}' already exists.", "كود مندوب المبيعات '{0}' موجود بالفعل."),
            ["SalesRep.InUse"] = new("Cannot delete a sales representative linked to a warehouse. Deactivate instead.", "لا يمكن حذف مندوب مبيعات مرتبط بمخزن. يمكنك تعطيله بدلاً من ذلك."),
            ["SalesRep.NotFound"] = new("Sales representative not found.", "مندوب المبيعات غير موجود."),
            ["SalesRep.UserAlreadyLinked"] = new("This user is already linked to another sales representative.", "هذا المستخدم مرتبط بمندوب مبيعات آخر بالفعل."),
            ["SalesRepresentative.Inactive"] = new("Cannot assign an inactive sales representative.", "لا يمكن تعيين مندوب مبيعات غير نشط."),
            ["SalesRepresentative.NotFound"] = new("Selected sales representative does not exist.", "مندوب المبيعات المحدد غير موجود."),
            ["SalesTarget.Conflict"] = new("Sales target was modified concurrently. Please reload and try again.", "تم تعديل هدف المبيعات بواسطة مستخدم آخر. يرجى تحديث الصفحة والمحاولة مرة أخرى."),
            ["SalesTarget.NotFound"] = new("No active sales target found for the selected representative and year.", "لا يوجد هدف مبيعات نشط للمندوب والسنة المحددين."),

            // Settings
            ["Settings.NotInitialized"] = new("System settings record was not found.", "سجل إعدادات النظام غير موجود."),
            ["Settings.InvalidFinancialYear"] = new("The configured financial year dates are invalid.", "تواريخ السنة المالية المُدخلة غير صالحة."),
            ["Settings.InvalidLogo"] = new("The uploaded logo file is invalid. Please upload a valid image file.", "ملف الشعار المرفق غير صالح. يرجى رفع صورة صحيحة."),
            ["Treasury.InsufficientCashBalance"] = new("Insufficient cash balance in the main treasury to complete this operation.", "رصيد الخزينة الرئيسية غير كافٍ لإتمام هذه العملية."),
            ["VehicleExpense.DomainError"] = new("The vehicle expense operation violates a business rule.", "عملية مصروف السيارة تخالف أحد قواعد العمل."),

            // Validation
            ["Validation.DisbursedAmount"] = new("Disbursed amount must be greater than zero when no carried-forward balance is available.", "يجب أن يكون المبلغ المنصرف أكبر من صفر عند عدم وجود رصيد مرحّل."),
            ["Validation.Failed"] = new("One or more validation errors occurred.", "يوجد خطأ أو أكثر في البيانات المدخلة."),
            ["Validation.FinancialYear"] = new("A valid financial year between 2000 and 2100 is required.", "يجب إدخال سنة مالية صحيحة بين 2000 و2100."),
            ["Validation.NegativeTarget"] = new("Monthly target amounts cannot be negative.", "لا يمكن أن تكون أهداف المبيعات الشهرية سالبة."),
            ["Validation.SalesRepresentativeId"] = new("Sales representative is required.", "يجب اختيار مندوب المبيعات."),

            // Vehicles & Custody
            ["Vehicle.ActiveCustodyExists"] = new("Cannot end assignment for vehicle '{0}' while an active custody is unsettled. Please settle it first.", "لا يمكن إنهاء عهدة السيارة '{0}' لوجود عهدة مالية نشطة غير مسوّاة. يرجى تسويتها أولاً."),
            ["Vehicle.CustodyHandoverRequired"] = new("Cannot reassign vehicle '{0}' directly while an active custody is open. Use Open Custody Handover instead.", "لا يمكن إعادة تعيين السيارة '{0}' مباشرة أثناء وجود عهدة نشطة. يرجى استخدام تسليم العهدة المفتوحة."),
            ["Vehicle.DuplicatePlate"] = new("Vehicle with plate number '{0}' already exists.", "توجد سيارة بنفس رقم اللوحة '{0}' بالفعل."),
            ["Vehicle.HasTransactions"] = new("Cannot delete a vehicle with expenses or custody cycles. Mark vehicle Inactive or Scrapped instead.", "لا يمكن حذف سيارة لها مصروفات أو عهد. يمكنك تعطيلها بدلاً من ذلك."),
            ["Vehicle.NoActiveAssignment"] = new("Vehicle '{0}' has no active responsible person assigned. Please assign one first.", "السيارة '{0}' غير معيّنة لمسؤول نشط. يرجى تعيين مسؤول أولاً."),
            ["Vehicle.NoAssignment"] = new("Vehicle '{0}' does not have an assignment covering the expense date.", "لا يوجد تعيين للسيارة '{0}' يغطي تاريخ المصروف."),
            ["Vehicle.NotActive"] = new("Cannot perform this action on inactive vehicle '{0}'.", "لا يمكن تنفيذ هذا الإجراء على السيارة غير النشطة '{0}'."),
            ["Vehicle.NotFound"] = new("Vehicle not found.", "السيارة غير موجودة."),
            ["VehicleAssignment.NotActive"] = new("Assignment is already ended.", "تم إنهاء هذا التعيين بالفعل."),
            ["VehicleAssignment.NotFound"] = new("Assignment not found.", "التعيين غير موجود."),
            ["VehicleCustody.ActiveCustodyConflict"] = new("Cannot reopen this custody because another active unsettled custody exists for the vehicle or responsible person.", "لا يمكن إعادة فتح هذه العهدة لوجود عهدة نشطة أخرى لنفس السيارة أو المسؤول."),
            ["VehicleCustody.ActivePersonExists"] = new("The assigned responsible person already has an active unsettled custody on another vehicle. Please settle it first.", "المسؤول المحدد لديه بالفعل عهدة نشطة غير مسوّاة على سيارة أخرى. يرجى تسويتها أولاً."),
            ["VehicleCustody.ActiveVehicleExists"] = new("Vehicle '{0}' already has an active unsettled custody. Please settle it before disbursing a new custody.", "السيارة '{0}' لديها بالفعل عهدة نشطة غير مسوّاة. يرجى تسويتها قبل صرف عهدة جديدة."),
            ["VehicleCustody.Conflict"] = new("Cannot disburse custody due to an existing active custody or concurrent carry-forward claim. Please reload and try again.", "تعذر صرف العهدة لوجود عهدة نشطة أو تعارض متزامن. يرجى تحديث الصفحة والمحاولة مرة أخرى."),
            ["VehicleCustody.SameResponsiblePerson"] = new("The new responsible person must be different from the current custody holder.", "يجب أن يكون المسؤول الجديد مختلفاً عن حامل العهدة الحالي."),
            ["VehicleExpense.AlreadySettled"] = new("Cannot cancel an expense that has been settled in a custody cycle. Cancel the custody settlement first.", "لا يمكن إلغاء مصروف تمت تسويته في دورة عهدة. يرجى إلغاء تسوية العهدة أولاً."),
            ["VehicleExpense.AssignmentSelectionRequired"] = new("Multiple vehicle assignments cover this expense date. Please explicitly select the responsible assignment.", "يوجد أكثر من تعيين للسيارة في تاريخ هذا المصروف. يرجى تحديد التعيين المسؤول صراحةً."),
            ["VehicleExpense.AttributionStale"] = new("Expense assignment attribution is no longer valid for its expense date. Update and re-save the draft before approving.", "نسبة المصروف إلى المسؤول لم تعد صالحة لتاريخه. يرجى تحديث المسودة وإعادة حفظها قبل الاعتماد."),
            ["VehicleExpense.CancelReasonRequired"] = new("Cancellation reason is required.", "يجب إدخال سبب الإلغاء."),
            ["VehicleExpense.CannotDelete"] = new("Cannot delete expense '{0}' in its current status.", "لا يمكن حذف المصروف '{0}' في حالته الحالية."),
            ["VehicleExpense.Immutable"] = new("Expense '{0}' cannot be modified in its current status.", "لا يمكن تعديل المصروف '{0}' في حالته الحالية."),
            ["VehicleExpense.InvalidAssignmentForDate"] = new("Selected assignment does not cover this expense date for vehicle '{0}'.", "التعيين المحدد لا يغطي تاريخ هذا المصروف للسيارة '{0}'."),
            ["VehicleExpense.InvalidStatus"] = new("Only Draft expenses can be approved.", "يمكن اعتماد المصروفات المسودة فقط."),
            ["VehicleExpense.NotFound"] = new("Vehicle expense not found.", "مصروف السيارة غير موجود."),
            ["VehicleOdometerLog.NotFound"] = new("Odometer log not found.", "سجل العداد غير موجود."),
            ["VehicleWeeklyCustody.CarryForwardAlreadyUsed"] = new("Cannot cancel settlement because the carried forward balance was already consumed in a subsequent custody.", "لا يمكن إلغاء التسوية لأن الرصيد المرحّل تم استخدامه بالفعل في عهدة لاحقة."),
            ["VehicleWeeklyCustody.NotActive"] = new("Custody cannot be settled in its current status.", "لا يمكن تسوية العهدة في حالتها الحالية."),
            ["VehicleWeeklyCustody.NotFound"] = new("Custody record not found.", "سجل العهدة غير موجود."),
            ["VehicleWeeklyCustody.NotSettled"] = new("Custody settlement cannot be cancelled in its current status.", "لا يمكن إلغاء تسوية العهدة في حالتها الحالية."),

            // Warehouses
            ["Warehouse.AccessDenied"] = new("You do not have access to this warehouse.", "ليس لديك صلاحية للوصول إلى هذا المخزن."),
            ["Warehouse.DuplicateCode"] = new("Warehouse code '{0}' already exists.", "كود المخزن '{0}' موجود بالفعل."),
            ["Warehouse.HasTransactions"] = new("Cannot delete a warehouse that has stock transactions. Deactivate it instead.", "لا يمكن حذف مخزن له حركات مخزنية. يمكنك تعطيله بدلاً من ذلك."),
            ["Warehouse.MultipleMainNotAllowed"] = new("Only one Main Warehouse is allowed in the system.", "يُسمح بوجود مخزن رئيسي واحد فقط في النظام."),
            ["Warehouse.NotFound"] = new("Warehouse not found.", "المخزن غير موجود."),
            ["Warehouse.SalesRepAlreadyAssigned"] = new("This sales representative already has a dedicated warehouse.", "مندوب المبيعات هذا لديه مخزن مخصص بالفعل.")
        });

    public static string NormalizeLanguage(string? languageHeaderOrCode)
    {
        if (string.IsNullOrWhiteSpace(languageHeaderOrCode))
            return "en";

        var firstToken = languageHeaderOrCode.Split(',')[0].Trim();
        return firstToken.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
    }

    public static string Resolve(
        string? code,
        string? languageHeaderOrCode,
        string? originalMessage = null,
        string? correlationId = null)
    {
        var lang = NormalizeLanguage(languageHeaderOrCode);
        var isAr = lang == "ar";

        if (string.Equals(code, "Server.UnexpectedError", StringComparison.OrdinalIgnoreCase))
        {
            var refId = string.IsNullOrWhiteSpace(correlationId) ? "-" : correlationId;
            return isAr
                ? $"حدث خطأ غير متوقع. يرجى التواصل مع الدعم الفني وتزويدهم بالرقم المرجعي: {refId}."
                : $"An unexpected error occurred. Please contact support with reference number: {refId}.";
        }

        if (!string.IsNullOrWhiteSpace(code) && Entries.TryGetValue(code, out var entry))
        {
            var template = isAr ? entry.Ar : entry.En;
            if (!template.Contains("{0}", StringComparison.Ordinal))
                return template;

            var paramValue = ExtractParameter(originalMessage);
            if (!string.IsNullOrWhiteSpace(paramValue))
                return template.Replace("{0}", paramValue, StringComparison.Ordinal);

            // Clean fallback when template has {0} but original message has no quoted value
            return template.Replace(" '{0}'", string.Empty, StringComparison.Ordinal)
                           .Replace(" ({0})", string.Empty, StringComparison.Ordinal)
                           .Replace("{0}", string.Empty, StringComparison.Ordinal)
                           .Trim();
        }

        if (!string.IsNullOrWhiteSpace(originalMessage))
            return originalMessage;

        return isAr
            ? "حدث خطأ غير متوقع. يرجى المحاولة مرة أخرى."
            : "An unexpected error occurred. Please try again.";
    }

    private static string? ExtractParameter(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return null;

        var match = SingleQuotedValueRegex().Match(message);
        if (match.Success)
            return match.Groups[1].Value;

        return null;
    }
}
