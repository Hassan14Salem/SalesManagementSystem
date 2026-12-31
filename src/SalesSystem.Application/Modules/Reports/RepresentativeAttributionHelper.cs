namespace SalesSystem.Application.Modules.Reports;

/// <summary>
/// Shared representative attribution rules for sales collections and reconciliation.
/// </summary>
internal static class RepresentativeAttributionHelper
{
    public const int UnassignedRepresentativeId = 0;
    public const string UnassignedRepresentativeCode = "-";
    public const string UnassignedRepresentativeNameAr = "غير محدد";
    public const string UnassignedRepresentativeNameEn = "Unassigned Representative";

    /// <summary>
    /// Attributes a CustomerCollection voucher strictly by link status:
    /// - Linked vouchers (SalesInvoiceId != null) follow the invoice's SalesRepresentativeId verbatim (null = Unassigned, never falling back to Customer).
    /// - Unlinked vouchers (SalesInvoiceId == null) follow the customer's current SalesRepresentativeId (null = Unassigned).
    /// </summary>
    public static int? ResolveVoucherRepresentativeId(
        int? salesInvoiceId,
        int? invoiceRepresentativeId,
        int? customerRepresentativeId) =>
        salesInvoiceId.HasValue ? invoiceRepresentativeId : customerRepresentativeId;
}
