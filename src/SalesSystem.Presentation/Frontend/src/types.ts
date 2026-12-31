export interface ApiError {
  code: string;
  message: string;
  type: number;
  correlationId?: string;
  validationErrors?: Record<string, string[]>;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface CurrentUser {
  id: number;
  username: string;
  fullNameAr: string;
  fullNameEn: string;
  roleId: number;
  roleNameAr: string;
  roleNameEn: string;
  canAccessAllWarehouses: boolean;
  permissions: string[];
  allowedWarehouseIds: number[];
}

export interface PermissionDefinitionDto {
  code: string;
  moduleKey: string;
  moduleNameAr: string;
  moduleNameEn: string;
  actionKey: string;
  actionNameAr: string;
  actionNameEn: string;
}

export interface RoleDto {
  id: number;
  nameAr: string;
  nameEn: string;
  description?: string;
  isSystemRole: boolean;
  isActive: boolean;
  usersCount: number;
  permissionsCount: number;
  rowVersion: string;
}

export interface RoleDetailDto {
  id: number;
  nameAr: string;
  nameEn: string;
  description?: string;
  isSystemRole: boolean;
  isActive: boolean;
  rowVersion: string;
  permissionCodes: string[];
}

export interface UserDto {
  id: number;
  username: string;
  fullNameAr: string;
  fullNameEn: string;
  roleId: number;
  roleNameAr: string;
  roleNameEn: string;
  isActive: boolean;
  salesRepresentativeId?: number;
  salesRepresentativeNameAr?: string;
  salesRepresentativeNameEn?: string;
  assignedWarehouseIds: number[];
  rowVersion: string;
}

export interface LoginResponse {
  accessToken: string;
  user: CurrentUser;
}

export interface CountryDto {
  id: number;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  rowVersion: string;
}

export interface CityDto {
  id: number;
  countryId: number;
  countryNameAr: string;
  countryNameEn: string;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  rowVersion: string;
}

export interface AreaDto {
  id: number;
  cityId: number;
  cityNameAr: string;
  cityNameEn: string;
  countryId: number;
  countryNameAr: string;
  countryNameEn: string;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  rowVersion: string;
}

export interface SalesRepresentativeDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  phone?: string;
  userId?: number;
  isActive: boolean;
  rowVersion: string;
}

export interface WarehouseDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  type: 1 | 2;
  salesRepresentativeId?: number;
  salesRepresentativeNameAr?: string;
  salesRepresentativeNameEn?: string;
  isActive: boolean;
  rowVersion: string;
}

export interface ProductCategoryDto {
  id: number;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  rowVersion: string;
}

export interface UnitDto {
  id: number;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  rowVersion: string;
}

export interface ProductUnitDto {
  id: number;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  conversionFactor: number;
  isPurchaseUnit: boolean;
  isSalesUnit: boolean;
}

export interface ProductDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  description?: string;
  categoryId: number;
  categoryNameAr: string;
  categoryNameEn: string;
  baseUnitId: number;
  baseUnitNameAr: string;
  baseUnitNameEn: string;
  defaultSellingPrice: number;
  isActive: boolean;
  rowVersion: string;
}

export interface ProductDetailDto extends ProductDto {
  additionalUnits: ProductUnitDto[];
}

export interface ProductBatchDto {
  id: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  batchNumber: string;
  productionDate?: string;
  expirationDate?: string;
  isActive: boolean;
  rowVersion: string;
}

export interface CustomerDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  phone?: string;
  email?: string;
  areaId: number;
  areaNameAr: string;
  areaNameEn: string;
  cityId: number;
  cityNameAr: string;
  cityNameEn: string;
  countryId: number;
  countryNameAr: string;
  countryNameEn: string;
  salesRepresentativeId?: number | null;
  salesRepresentativeCode?: string | null;
  salesRepresentativeNameAr?: string | null;
  salesRepresentativeNameEn?: string | null;
  detailedAddress?: string;
  creditLimit: number;
  hasUnlimitedCredit: boolean;
  isActive: boolean;
  rowVersion: string;
}

export interface CustomerSalesRepresentativeAssignmentDto {
  id: number;
  customerId: number;
  salesRepresentativeId: number;
  salesRepresentativeCode: string;
  salesRepresentativeNameAr: string;
  salesRepresentativeNameEn: string;
  assignedAtUtc: string;
  assignedBy: string;
  endedAtUtc?: string | null;
  endedBy?: string | null;
  isCurrent: boolean;
  notes?: string | null;
}

export interface SupplierDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  phone?: string;
  email?: string;
  areaId: number;
  areaNameAr: string;
  areaNameEn: string;
  cityId: number;
  cityNameAr: string;
  cityNameEn: string;
  countryId: number;
  countryNameAr: string;
  countryNameEn: string;
  detailedAddress?: string;
  isActive: boolean;
  rowVersion: string;
}

export type FinancialYearMode = 1 | 2;
export type CurrencySymbolPosition = 1 | 2;
export type NumberFormatMode = 1 | 2;
export type DocumentOutputLanguage = 1 | 2 | 3;
export type InvoicePaperSize = 1 | 2 | 3;
export type ProductExpiryPolicy = 1 | 2 | 3;

export interface SystemSettingsDto {
  id: number;
  companyNameAr: string;
  companyNameEn: string;
  logoBase64?: string | null;
  logoContentType?: string | null;
  companyAddressAr?: string | null;
  companyAddressEn?: string | null;
  primaryPhone?: string | null;
  secondaryPhone?: string | null;
  email?: string | null;
  website?: string | null;
  taxRegistrationNumber?: string | null;
  currencyCode: string;
  currencyNameAr: string;
  currencyNameEn: string;
  currencySymbol: string;
  currencyDecimalPlaces: number;
  currencySymbolPosition: CurrencySymbolPosition;
  financialYearMode: FinancialYearMode;
  financialYearStartDate: string;
  financialYearEndDate: string;
  isTaxEnabled: boolean;
  defaultTaxRate: number;
  pricesIncludeTax: boolean;
  defaultLanguage: "ar" | "en";
  dateFormat: string;
  numberFormatMode: NumberFormatMode;
  documentOutputLanguage: DocumentOutputLanguage;
  defaultPageSize: number;
  compactTables: boolean;
  showDashboardSummary: boolean;
  salesInvoicePrefix: string;
  purchaseInvoicePrefix: string;
  salesReturnPrefix: string;
  purchaseReturnPrefix: string;
  inventoryTransferPrefix: string;
  receiptPrefix: string;
  paymentPrefix: string;
  documentSequenceDigits: number;
  includeYearInDocumentNumber: boolean;
  showCompanyLogoOnInvoices: boolean;
  showCompanyAddressOnInvoices: boolean;
  showCompanyPhoneOnInvoices: boolean;
  showTaxNumberOnInvoices: boolean;
  showBatchAndExpiryOnInvoices: boolean;
  invoicePaperSize: InvoicePaperSize;
  invoiceHeaderTextAr?: string | null;
  invoiceHeaderTextEn?: string | null;
  invoiceFooterTextAr?: string | null;
  invoiceFooterTextEn?: string | null;
  allowNegativeStock: boolean;
  enableMinimumStockAlerts: boolean;
  defaultMinimumStockThreshold: number;
  enableExpiryNotifications: boolean;
  expiryWarningDays: number;
  expiryPolicy: ProductExpiryPolicy;
  notifyLowStock: boolean;
  notifyNearExpiry: boolean;
  notifyOverdueCustomerBalance: boolean;
  notifyOverdueSupplierPayable: boolean;
  notifyPendingApprovals: boolean;
  nearExpiryReminderDays: number;
  overdueBalanceReminderDays: number;
  notificationRefreshMinutes: number;
  rowVersion: string;
}

export interface RuntimeSettingsDto {
  companyNameAr: string;
  companyNameEn: string;
  logoBase64?: string | null;
  logoContentType?: string | null;
  companyAddressAr?: string | null;
  companyAddressEn?: string | null;
  primaryPhone?: string | null;
  secondaryPhone?: string | null;
  taxRegistrationNumber?: string | null;
  currencyCode: string;
  currencySymbol: string;
  currencyDecimalPlaces: number;
  currencySymbolPosition: CurrencySymbolPosition;
  financialYearMode: FinancialYearMode;
  financialYearStartDate: string;
  financialYearEndDate: string;
  isTaxEnabled: boolean;
  defaultTaxRate: number;
  effectiveTaxRate: number;
  pricesIncludeTax: boolean;
  defaultLanguage: "ar" | "en";
  dateFormat: string;
  numberFormatMode: NumberFormatMode;
  documentOutputLanguage: DocumentOutputLanguage;
  defaultPageSize: number;
  compactTables: boolean;
  showDashboardSummary: boolean;
  salesInvoicePrefix: string;
  purchaseInvoicePrefix: string;
  salesReturnPrefix: string;
  purchaseReturnPrefix: string;
  inventoryTransferPrefix: string;
  receiptPrefix: string;
  paymentPrefix: string;
  documentSequenceDigits: number;
  includeYearInDocumentNumber: boolean;
  showCompanyLogoOnInvoices: boolean;
  showCompanyAddressOnInvoices: boolean;
  showCompanyPhoneOnInvoices: boolean;
  showTaxNumberOnInvoices: boolean;
  showBatchAndExpiryOnInvoices: boolean;
  invoicePaperSize: InvoicePaperSize;
  invoiceHeaderTextAr?: string | null;
  invoiceHeaderTextEn?: string | null;
  invoiceFooterTextAr?: string | null;
  invoiceFooterTextEn?: string | null;
  allowNegativeStock: boolean;
  enableMinimumStockAlerts: boolean;
  defaultMinimumStockThreshold: number;
  enableExpiryNotifications: boolean;
  expiryWarningDays: number;
  expiryPolicy: ProductExpiryPolicy;
  notifyLowStock: boolean;
  notifyNearExpiry: boolean;
  notifyOverdueCustomerBalance: boolean;
  notifyOverdueSupplierPayable: boolean;
  notifyPendingApprovals: boolean;
  nearExpiryReminderDays: number;
  overdueBalanceReminderDays: number;
  notificationRefreshMinutes: number;
}

export type InventoryDocumentType = 1 | 2 | 3 | 4;
export type DocumentStatus = 1 | 2 | 3;
export type StockStatus = 1 | 2 | 3;
export type StockMovementDirection = 1 | 2;
export type StockReferenceType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10;

export interface InventoryDocumentLineDto {
  id: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  expirationDate?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  unitCost: number;
  lineTotal: number;
  stockStatus: StockStatus;
  targetStockStatus?: StockStatus | null;
  reason?: string | null;
  notes?: string | null;
}

export interface InventoryDocumentDto {
  id: number;
  documentType: InventoryDocumentType;
  documentNumber: string;
  documentDate: string;
  status: DocumentStatus;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  destinationWarehouseId?: number | null;
  destinationWarehouseNameAr?: string | null;
  destinationWarehouseNameEn?: string | null;
  transferDirection?: 1 | 2 | null;
  reason?: string | null;
  notes?: string | null;
  lineCount: number;
  totalValue: number;
  createdAtUtc: string;
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface InventoryDocumentDetailDto extends InventoryDocumentDto {
  lines: InventoryDocumentLineDto[];
}

export interface StockBalanceDto {
  id: number;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  warehouseType: 1 | 2;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  baseUnitNameAr: string;
  baseUnitNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  expirationDate?: string | null;
  stockStatus: StockStatus;
  quantityOnHand: number;
  averageCost: number;
  totalValue: number;
  isLowStock: boolean;
}

export interface StockTransactionDto {
  id: number;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  stockStatus: StockStatus;
  direction: StockMovementDirection;
  unitCost: number;
  totalCost: number;
  balanceAfter: number;
  referenceType: StockReferenceType;
  referenceId: number;
  referenceNumber: string;
  isReversal: boolean;
  transactionDateUtc: string;
  username?: string | null;
  notes?: string | null;
}

export type SalesPaymentType = 1 | 2 | 3;
export type DiscountType = 1 | 2;
export type SalesExpenseType = 1 | 2 | 3 | 4 | 5;
export type CustomerTransactionType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12;

export interface CustomerCreditStatusDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  creditLimit: number;
  hasUnlimitedCredit: boolean;
  receivableBalance: number;
  refundPayableBalance: number;
  remainingAvailableCredit?: number | null;
}

export interface SalesInvoiceDefaultsDto {
  defaultWarehouseId?: number | null;
  defaultWarehouseNameAr?: string | null;
  defaultWarehouseNameEn?: string | null;
  effectiveTaxRate: number;
  isTaxEnabled: boolean;
}

export interface SalesInvoiceLineDto {
  id: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  returnedBaseQuantity: number;
  remainingReturnableBaseQuantity: number;
  unitPrice: number;
  discountType: DiscountType;
  discountValue: number;
  discountAmount: number;
  lineNetAmount: number;
  unitCostAtSale: number;
  totalCostAtSale: number;
  lineProfitAtSale: number;
  notes?: string | null;
}

export interface SalesInvoiceExpenseDto {
  id: number;
  expenseType: SalesExpenseType;
  description: string;
  amount: number;
}

export interface SalesInvoiceDto {
  id: number;
  invoiceNumber: string;
  invoiceDate: string;
  status: DocumentStatus;
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  salesRepresentativeId?: number | null;
  salesRepresentativeNameAr?: string | null;
  salesRepresentativeNameEn?: string | null;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  paymentType: SalesPaymentType;
  goodsSubtotal: number;
  headerDiscountAmount: number;
  netGoodsTotal: number;
  totalSellingExpenses: number;
  taxRate: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
  totalCostOfGoodsSold: number;
  returnedSubtotalAmount: number;
  returnedTotalAmount: number;
  returnedCostOfGoodsSold: number;
  netHistoricalProfit: number;
  lineCount: number;
  createdAtUtc: string;
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface SalesInvoiceDetailDto extends SalesInvoiceDto {
  headerDiscountType: DiscountType;
  headerDiscountValue: number;
  returnedTaxAmount: number;
  paymentMethod?: PaymentMethod | null;
  paymentAccountType?: PaymentAccountType | null;
  bankAccountId?: number | null;
  bankAccountName?: string | null;
  paymentReference?: string | null;
  notes?: string | null;
  lines: SalesInvoiceLineDto[];
  expenses: SalesInvoiceExpenseDto[];
}

export interface InvoiceFinancialSummaryDto {
  goodsSubtotal: number;
  lineDiscounts: number;
  headerDiscountAmount: number;
  totalDiscount: number;
  netGoodsTotal: number;
  totalSellingExpenses: number;
  taxRate: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
}

export interface PurchaseInvoiceFinancialSummaryDto {
  goodsSubtotal: number;
  lineDiscounts: number;
  headerDiscountAmount: number;
  totalDiscount: number;
  netGoodsTotal: number;
  totalExpenses: number;
  eligibleInventoryExpenses: number;
  taxRate: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
}

export interface SalesReturnLineDto {
  id: number;
  salesInvoiceLineId: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  unitPrice: number;
  taxRate: number;
  lineSubtotal: number;
  lineTotal: number;
  unitCostAtSale: number;
  lineReturnedCost: number;
  stockStatus: StockStatus;
  reason?: string | null;
  notes?: string | null;
}

export interface SalesReturnDto {
  id: number;
  returnNumber: string;
  returnDate: string;
  status: DocumentStatus;
  salesInvoiceId: number;
  originalInvoiceNumber: string;
  customerId: number;
  customerNameAr: string;
  customerNameEn: string;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  subtotal: number;
  taxAmount: number;
  totalReturnAmount: number;
  returnedCostOfGoodsSold: number;
  receivableDeductionAmount: number;
  refundPayableAmount: number;
  reason: string;
  notes?: string | null;
  createdAtUtc: string;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface SalesReturnDetailDto extends SalesReturnDto {
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  lines: SalesReturnLineDto[];
}

export interface CustomerBalanceDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  creditLimit: number;
  hasUnlimitedCredit: boolean;
  receivableBalance: number;
  refundPayableBalance: number;
  remainingAvailableCredit?: number | null;
  netReceivableBalance: number;
}

export interface CustomerTransactionDto {
  id: number;
  customerId: number;
  customerNameAr: string;
  customerNameEn: string;
  transactionType: CustomerTransactionType;
  amount: number;
  receivableDelta: number;
  receivableBalanceAfter: number;
  refundPayableDelta: number;
  refundPayableBalanceAfter: number;
  referenceNumber: string;
  isReversal: boolean;
  transactionDateUtc: string;
  username?: string | null;
  notes?: string | null;
  invoiceType?: string | null;
  invoiceTypeAr?: string | null;
  invoiceTypeEn?: string | null;
  paidAmount?: number | null;
  invoiceDebt?: number | null;
}

export type StatementRowType = 1 | 2 | 3 | 4 | 5;

export interface StatementFlatRowDto {
  rowType: StatementRowType;
  documentId?: number | null;
  documentNumber?: string | null;
  transactionDateUtc?: string | null;
  transactionTypeCode: string;
  descriptionAr: string;
  descriptionEn: string;
  isReversal: boolean;
  productCode?: string | null;
  productNameAr?: string | null;
  productNameEn?: string | null;
  unitNameAr?: string | null;
  unitNameEn?: string | null;
  quantity?: number | null;
  unitPrice?: number | null;
  lineDiscountAmount?: number | null;
  taxRate?: number | null;
  lineTaxAmount?: number | null;
  lineTotal?: number | null;
  headerDiscountAmount?: number | null;
  documentTaxAmount?: number | null;
  documentTotal?: number | null;
  debit?: number | null;
  credit?: number | null;
  balanceAfter?: number | null;
  refundBalanceAfter?: number | null;
  notes?: string | null;
}

export interface CustomerFlatStatementDto {
  customerId?: number | null;
  fromDate?: string | null;
  toDate?: string | null;
  openingReceivableBalance: number;
  openingRefundPayableBalance: number;
  closingReceivableBalance: number;
  closingRefundPayableBalance: number;
  rows: StatementFlatRowDto[];
  totalDocumentCount: number;
  pageNumber: number;
  pageSize: number;
}


export interface BatchExpiryReportItemDto {
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId: number;
  batchNumber: string;
  productionDate?: string | null;
  expirationDate: string;
  stockStatus: StockStatus;
  quantityOnHand: number;
  daysUntilExpiry: number;
  isExpired: boolean;
}

export type PurchasePaymentType = 1 | 2 | 3;
export type PaymentMethod = 1 | 2 | 3 | 4;
export type PaymentAccountType = 1 | 2;
export type PurchaseExpenseType = 1 | 2 | 3 | 4 | 5 | 6;
export type SupplierTransactionType = 1 | 2 | 3 | 4 | 5 | 6;

export interface PurchaseInvoiceLineDto {
  id: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  returnedBaseQuantity: number;
  remainingReturnableBaseQuantity: number;
  unitPrice: number;
  discountAmount: number;
  lineNetAmount: number;
  allocatedExpenseAmount: number;
  landedBaseUnitCost: number;
  notes?: string | null;
}

export interface PurchaseInvoiceExpenseDto {
  id: number;
  expenseType: PurchaseExpenseType;
  description: string;
  amount: number;
  includeInInventoryCost: boolean;
}

export interface PurchaseInvoiceDto {
  id: number;
  invoiceNumber: string;
  invoiceDate: string;
  status: DocumentStatus;
  supplierId: number;
  supplierCode: string;
  supplierNameAr: string;
  supplierNameEn: string;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  paymentType: PurchasePaymentType;
  goodsSubtotal: number;
  headerDiscountAmount: number;
  netGoodsTotal: number;
  totalExpenses: number;
  eligibleInventoryExpenses: number;
  taxRate: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
  lineCount: number;
  createdAtUtc: string;
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface PurchaseInvoiceDetailDto extends PurchaseInvoiceDto {
  paymentMethod?: PaymentMethod | null;
  paymentAccountType?: PaymentAccountType | null;
  bankAccountId?: number | null;
  bankAccountName?: string | null;
  paymentReference?: string | null;
  notes?: string | null;
  lines: PurchaseInvoiceLineDto[];
  expenses: PurchaseInvoiceExpenseDto[];
}

export interface PurchaseReturnLineDto {
  id: number;
  purchaseInvoiceLineId: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  productBatchId?: number | null;
  batchNumber?: string | null;
  unitId: number;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  baseQuantity: number;
  unitPrice: number;
  taxRate: number;
  lineTotal: number;
  stockStatus: StockStatus;
  reason?: string | null;
  notes?: string | null;
}

export interface PurchaseReturnDto {
  id: number;
  returnNumber: string;
  returnDate: string;
  status: DocumentStatus;
  purchaseInvoiceId: number;
  originalInvoiceNumber: string;
  supplierId: number;
  supplierNameAr: string;
  supplierNameEn: string;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  subtotal: number;
  taxAmount: number;
  totalReturnAmount: number;
  payableDeductionAmount: number;
  refundReceivableAmount: number;
  reason: string;
  notes?: string | null;
  createdAtUtc: string;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface PurchaseReturnDetailDto extends PurchaseReturnDto {
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  lines: PurchaseReturnLineDto[];
}

export interface SupplierPaymentDto {
  id: number;
  paymentNumber: string;
  paymentDate: string;
  status: DocumentStatus;
  supplierId: number;
  supplierCode: string;
  supplierNameAr: string;
  supplierNameEn: string;
  purchaseInvoiceId?: number | null;
  invoiceNumber?: string | null;
  amount: number;
  paymentMethod: PaymentMethod;
  accountType: PaymentAccountType;
  bankAccountName?: string | null;
  referenceNumber?: string | null;
  notes?: string | null;
  isAutoGeneratedFromInvoice: boolean;
  createdAtUtc: string;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
}

export interface SupplierPaymentSummaryDto {
  totalCount: number;
  totalAmount: number;
}

export interface SupplierBalanceDto {
  supplierId: number;
  supplierCode: string;
  supplierNameAr: string;
  supplierNameEn: string;
  payableBalance: number;
  refundReceivableBalance: number;
  netPayableBalance: number;
}

export interface SupplierTransactionDto {
  id: number;
  supplierId: number;
  supplierNameAr: string;
  supplierNameEn: string;
  transactionType: SupplierTransactionType;
  amount: number;
  payableDelta: number;
  payableBalanceAfter: number;
  refundReceivableDelta: number;
  refundReceivableBalanceAfter: number;
  referenceNumber: string;
  isReversal: boolean;
  transactionDateUtc: string;
  username?: string | null;
  notes?: string | null;
}

export interface SupplierFlatStatementDto {
  supplierId?: number | null;
  fromDate?: string | null;
  toDate?: string | null;
  openingPayableBalance: number;
  openingRefundReceivableBalance: number;
  closingPayableBalance: number;
  closingRefundReceivableBalance: number;
  rows: StatementFlatRowDto[];
  totalDocumentCount: number;
  pageNumber: number;
  pageSize: number;
}



export type FinancialTransactionDirection = 1 | 2;
export type FinancialTransactionType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11;
export type FinancialVoucherType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9;
export type FinancialExpenseCategory = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9;

export interface CashTreasuryDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  currentBalance: number;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
  rowVersion: string;
}

export interface BankAccountDto {
  id: number;
  code: string;
  bankNameAr: string;
  bankNameEn: string;
  accountNumber: string;
  iban?: string | null;
  branchName?: string | null;
  currentBalance: number;
  isActive: boolean;
  createdAtUtc: string;
  rowVersion: string;
}

export interface FinancialVoucherDto {
  id: number;
  voucherNumber: string;
  voucherDate: string;
  voucherType: FinancialVoucherType;
  status: DocumentStatus;
  amount: number;
  paymentMethod: PaymentMethod;
  accountType?: PaymentAccountType | null;
  bankAccountId?: number | null;
  bankAccountNameAr?: string | null;
  bankAccountNameEn?: string | null;
  destinationAccountType?: PaymentAccountType | null;
  destinationBankAccountId?: number | null;
  destinationBankAccountNameAr?: string | null;
  destinationBankAccountNameEn?: string | null;
  adjustmentDirection?: FinancialTransactionDirection | null;
  expenseCategory?: FinancialExpenseCategory | null;
  customerId?: number | null;
  customerNameAr?: string | null;
  customerNameEn?: string | null;
  salesInvoiceId?: number | null;
  salesInvoiceNumber?: string | null;
  supplierId?: number | null;
  supplierNameAr?: string | null;
  supplierNameEn?: string | null;
  referenceNumber?: string | null;
  description: string;
  notes?: string | null;
  createdAtUtc: string;
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
  paymentSourceType?: string | null;
  paymentSourceTypeAr?: string | null;
  paymentSourceTypeEn?: string | null;
  totalInvoiceAmount?: number | null;
  remainingInvoiceAmount?: number | null;
  salesRepresentativeId?: number | null;
  salesRepresentativeNameAr?: string | null;
  salesRepresentativeNameEn?: string | null;
  employeeId?: number | null;
  employeeNameAr?: string | null;
  employeeNameEn?: string | null;
}

export interface FinancialTransactionDto {
  id: number;
  transactionDate: string;
  transactionDateUtc: string;
  transactionType: FinancialTransactionType;
  direction: FinancialTransactionDirection;
  accountType: PaymentAccountType;
  bankAccountId?: number | null;
  accountNameAr: string;
  accountNameEn: string;
  paymentMethod: PaymentMethod;
  amount: number;
  signedAmount: number;
  balanceAfter: number;
  relatedPartyType?: string | null;
  relatedPartyId?: number | null;
  relatedPartyNameAr?: string | null;
  relatedPartyNameEn?: string | null;
  referenceType: string;
  referenceId: number;
  referenceNumber: string;
  isReversal: boolean;
  username?: string | null;
  notes?: string | null;
}

export interface FinancialSummaryDto {
  mainCashTreasury: CashTreasuryDto;
  activeBankAccountsCount: number;
  totalBankBalance: number;
  totalLiquidBalance: number;
  totalCustomerReceivable: number;
  totalCustomerRefundPayable: number;
  totalSupplierPayable: number;
  totalSupplierRefundReceivable: number;
}

export interface AccountStatementItemLineDto {
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface AccountStatementLineDto {
  id: number;
  transactionDateUtc: string;
  transactionTypeLabel: string;
  referenceNumber: string;
  isReversal: boolean;
  debit: number;
  credit: number;
  runningBalance: number;
  username?: string | null;
  notes?: string | null;
  invoiceType?: string | null;
  invoiceTypeAr?: string | null;
  invoiceTypeEn?: string | null;
  paidAmount?: number | null;
  invoiceDebt?: number | null;
  itemLines?: AccountStatementItemLineDto[] | null;
  linkedPaymentNumbers?: string | null;
}

export interface AccountStatementDto {
  partyId: number;
  partyCode: string;
  partyNameAr: string;
  partyNameEn: string;
  fromDate?: string | null;
  toDate?: string | null;
  openingBalance: number;
  totalDebits: number;
  totalCredits: number;
  totalReturns: number;
  closingBalance: number;
  lines: PagedResult<AccountStatementLineDto>;
}

export interface AccountStatementSummaryDto {
  partyId?: number | null;
  fromDate?: string | null;
  toDate?: string | null;
  openingBalance: number;
  totalDebit: number;
  totalCredit: number;
  totalReturns: number;
  closingBalance: number;
  partyType: "Customer" | "Supplier";
  totalSales?: number;
  totalInvoicePaid?: number;
  totalInvoiceDebt?: number;
}

export type ExpenseClassification = 1 | 2;
export type OperatingExpenseSourceType = 1 | 2 | 3;

export interface ExpenseCategoryDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  isActive: boolean;
  createdAtUtc: string;
  rowVersion: string;
}

export interface ExpenseDto {
  id: number;
  expenseNumber: string;
  expenseDate: string;
  expenseCategoryId: number;
  categoryCode: string;
  categoryNameAr: string;
  categoryNameEn: string;
  classification: ExpenseClassification;
  status: DocumentStatus;
  amount: number;
  paymentMethod: PaymentMethod | null;
  accountType: PaymentAccountType | null;
  bankAccountId?: number | null;
  bankAccountNameAr?: string | null;
  bankAccountNameEn?: string | null;
  beneficiary: string;
  referenceNumber?: string | null;
  notes?: string | null;
  createdAtUtc: string;
  createdBy?: string | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  rowVersion: string;
  sourceType?: OperatingExpenseSourceType;
  sourceAccountLabelAr?: string | null;
  sourceAccountLabelEn?: string | null;
  vehicleId?: number | null;
  vehiclePlateNumber?: string | null;
}

export interface ExpenseCategoryBreakdownDto {
  categoryId?: number | null;
  categoryNameAr: string;
  categoryNameEn: string;
  classification: ExpenseClassification;
  count: number;
  totalAmount: number;
  sourceType?: OperatingExpenseSourceType;
}

export interface PurchaseInvoiceExpenseReportRowDto {
  id: number;
  purchaseInvoiceId: number;
  purchaseInvoiceNumber: string;
  invoiceDate: string;
  supplierId: number;
  supplierNameAr: string;
  supplierNameEn: string;
  expenseType: number;
  description: string;
  amount: number;
  includeInInventoryCost: boolean;
}

export interface ExpenseReportDto {
  totalOperatingExpenses: number;
  totalPurchaseInventoryCostExpenses: number;
  totalPurchaseNonInventoryExpenses: number;
  categoryBreakdown: ExpenseCategoryBreakdownDto[];
  operatingExpenses: PagedResult<ExpenseDto>;
  purchaseInvoiceExpenses: PurchaseInvoiceExpenseReportRowDto[];
}

export type ImportType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;
export type ImportJobStatus = 1 | 2 | 3 | 4;
export type FinancialOpeningType = 1 | 2 | 3 | 4;

export interface DataImportJobDto {
  id: number;
  importType: ImportType;
  fileName: string;
  totalRows: number;
  validRows: number;
  errorRows: number;
  status: ImportJobStatus;
  errorSummary?: string | null;
  createdAtUtc: string;
  createdBy: string;
}

export interface ImportRowValidationErrorDto {
  column: string;
  message: string;
}

export interface ImportRowPreviewDto<T = any> {
  rowNumber: number;
  isValid: boolean;
  errors: ImportRowValidationErrorDto[];
  data: T;
}

export interface ExcelImportPreviewResponse<T = any> {
  importType: ImportType;
  totalRows: number;
  validRows: number;
  errorRows: number;
  canCommit: boolean;
  rows: ImportRowPreviewDto<T>[];
}

export interface CommitImportRequest {
  importType: ImportType;
  fileName: string;
  rowsJson: string;
}

export interface CommitImportResultDto {
  jobId: number;
  importType: ImportType;
  totalProcessed: number;
  successCount: number;
  failureCount: number;
  message: string;
}

export interface OpeningBalanceSummaryDto {
  inventoryMainProductCount: number;
  inventoryMainTotalValue: number;
  inventorySubProductCount: number;
  inventorySubTotalValue: number;
  customerReceivableCount: number;
  customerReceivableTotal: number;
  supplierPayableCount: number;
  supplierPayableTotal: number;
  cashTreasuryTotal: number;
  bankAccountCount: number;
  bankAccountTotal: number;
}

export interface CreateInventoryOpeningBalanceLineRequest {
  productId: number;
  productBatchId?: number | null;
  batchNumber?: string | null;
  expiryDate?: string | null;
  unitId: number;
  quantity: number;
  unitCost: number;
  stockStatus: number;
  notes?: string | null;
}

export interface CreateInventoryOpeningBalanceRequest {
  warehouseId: number;
  documentDate: string;
  documentNumber?: string | null;
  notes?: string | null;
  lines: CreateInventoryOpeningBalanceLineRequest[];
}

export interface CreateFinancialOpeningBalanceRequest {
  openingType: FinancialOpeningType;
  customerId?: number | null;
  supplierId?: number | null;
  bankAccountId?: number | null;
  documentDate: string;
  amount: number;
  notes?: string | null;
}

// ==========================================
// REPORTS DTOs
// ==========================================

export interface RepresentativePerformanceRowDto {
  representativeId: number;
  representativeCode: string;
  representativeNameAr: string;
  representativeNameEn: string;
  phoneNumber?: string | null;
  assignedWarehouseId?: number | null;
  assignedWarehouseNameAr?: string | null;
  assignedWarehouseNameEn?: string | null;
  invoicesCount: number;
  grossSales: number;
  discountsAmount?: number;
  returnsAmount: number;
  netSales: number;
  collectionsAmount: number;
  outstandingCustomerBalance: number;
  // Customers breakdown
  totalCustomersCount?: number;
  activeCustomersCount?: number;
  inactiveCustomersCount?: number;
  // Targets & Achievement
  targetAmount?: number | null;
  achievementPercentage?: number | null;
  remainingTargetAmount?: number | null;
  isTargetDefined?: boolean;
  // Financial & Management Contribution
  salaryCost?: number | null;
  isSalaryDataAvailable?: boolean;
  incentivesAmount?: number | null;
  isIncentiveDataAvailable?: boolean;
  approvedVehicleExpenses?: number;
  grossProfit?: number;
  netContribution?: number | null;
  // Product Performance
  topSellingProductCode?: string | null;
  topSellingProductNameAr?: string | null;
  topSellingProductNameEn?: string | null;
  topSellingProductNetQuantity?: number;
  leastSellingProductCode?: string | null;
  leastSellingProductNameAr?: string | null;
  leastSellingProductNameEn?: string | null;
  leastSellingProductNetQuantity?: number;
}

export interface RepresentativePerformanceSummaryDto {
  totalRepresentatives: number;
  totalInvoicesCount: number;
  totalGrossSales: number;
  totalDiscountsAmount?: number;
  totalReturnsAmount: number;
  totalNetSales: number;
  totalCollectionsAmount: number;
  totalOutstandingCustomerBalances: number;
  // Extended Metrics
  totalCustomersCount?: number;
  totalActiveCustomersCount?: number;
  totalInactiveCustomersCount?: number;
  totalTargetAmount?: number | null;
  overallAchievementPercentage?: number | null;
  totalRemainingTargetAmount?: number | null;
  isTargetDefined?: boolean;
  totalSalaryCost?: number | null;
  isSalaryDataAvailable?: boolean;
  totalIncentivesAmount?: number | null;
  isIncentiveDataAvailable?: boolean;
  totalApprovedVehicleExpenses?: number;
  totalGrossProfit?: number;
  totalNetRepresentativeContribution?: number | null;
  assignedCollectionsAmount?: number;
  unassignedCollectionsAmount?: number;
}

export interface SalesRepresentativeTargetDto {
  id: number;
  salesRepresentativeId: number;
  salesRepresentativeCode: string;
  salesRepresentativeNameAr: string;
  salesRepresentativeNameEn: string;
  financialYear: number;
  version: number;
  isCurrent: boolean;
  month1Amount: number;
  month2Amount: number;
  month3Amount: number;
  month4Amount: number;
  month5Amount: number;
  month6Amount: number;
  month7Amount: number;
  month8Amount: number;
  month9Amount: number;
  month10Amount: number;
  month11Amount: number;
  month12Amount: number;
  annualTargetAmount: number;
  notes?: string | null;
  createdAtUtc: string;
  createdBy: string;
  supersededAtUtc?: string | null;
  supersededBy?: string | null;
}

export interface SetSalesRepresentativeTargetRequest {
  salesRepresentativeId: number;
  financialYear: number;
  month1Amount: number;
  month2Amount: number;
  month3Amount: number;
  month4Amount: number;
  month5Amount: number;
  month6Amount: number;
  month7Amount: number;
  month8Amount: number;
  month9Amount: number;
  month10Amount: number;
  month11Amount: number;
  month12Amount: number;
  notes?: string | null;
}

export interface SalesRepresentativeSalaryDto {
  id: number;
  salesRepresentativeId: number;
  salesRepresentativeCode: string;
  salesRepresentativeNameAr: string;
  salesRepresentativeNameEn: string;
  monthlyBaseSalary: number;
  effectiveFromDate: string;
  effectiveToDate?: string | null;
  isCurrent: boolean;
  notes?: string | null;
  createdAtUtc: string;
  voucherNumber?: string | null;
}

export interface EmployeeSalaryDto {
  id: number;
  employeeId: number;
  employeeCode: string;
  employeeNameAr: string;
  employeeNameEn: string;
  department?: string | null;
  jobTitle: string;
  monthlyBaseSalary: number;
  effectiveFromDate: string;
  effectiveToDate?: string | null;
  isCurrent: boolean;
  notes?: string | null;
  createdAtUtc: string;
  voucherNumber?: string | null;
}

export interface SalesRepresentativeIncentiveDto {
  id: number;
  salesRepresentativeId: number;
  salesRepresentativeCode: string;
  salesRepresentativeNameAr: string;
  salesRepresentativeNameEn: string;
  year: number;
  month: number;
  transactionDate: string;
  amount: number;
  description: string;
  status: string;
  createdAtUtc: string;
  voucherNumber?: string | null;
}

export interface EmployeeIncentiveDto {
  id: number;
  employeeId: number;
  employeeCode: string;
  employeeNameAr: string;
  employeeNameEn: string;
  department?: string | null;
  jobTitle: string;
  year: number;
  month: number;
  transactionDate: string;
  amount: number;
  description: string;
  status: string;
  createdAtUtc: string;
  voucherNumber?: string | null;
}

export interface RepresentativePerformanceReportDto {
  summary: RepresentativePerformanceSummaryDto;
  pagedRows: PagedResult<RepresentativePerformanceRowDto>;
}

export interface CustomerPerformanceRowDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  phone?: string | null;
  phoneNumber?: string | null;
  areaNameAr?: string | null;
  areaNameEn?: string | null;
  cityNameAr?: string | null;
  cityNameEn?: string | null;
  invoicesCount: number;
  totalPurchases: number;
  discountsAmount?: number;
  returnsAmount: number;
  netPurchases: number;
  collectionsAmount: number;
  outstandingBalance: number;
  lastPurchaseDate?: string | null;
}

export interface CustomerPerformanceSummaryDto {
  totalCustomers: number;
  totalInvoicesCount: number;
  totalPurchases: number;
  totalDiscountsAmount?: number;
  totalReturnsAmount: number;
  totalNetPurchases: number;
  totalCollectionsAmount: number;
  totalOutstandingBalance: number;
}

export interface CustomerPerformanceReportDto {
  summary: CustomerPerformanceSummaryDto;
  pagedRows: PagedResult<CustomerPerformanceRowDto>;
}

export interface ProductPerformanceRowDto {
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  categoryNameAr?: string | null;
  categoryNameEn?: string | null;
  baseUnitNameAr?: string | null;
  baseUnitNameEn?: string | null;
  quantitySold: number;
  salesValue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  profitMarginPercentage: number;
  profitabilityRank: number;
  topSalesRepresentativeId?: number | null;
  topSalesRepresentativeCode?: string | null;
  topSalesRepresentativeNameAr?: string | null;
  topSalesRepresentativeNameEn?: string | null;
  topRepresentativeSoldQuantity?: number;
}

export interface ProductRepresentativeSalesDetailDto {
  salesRepresentativeId?: number | null;
  salesRepresentativeCode?: string | null;
  salesRepresentativeNameAr: string;
  salesRepresentativeNameEn: string;
  grossSoldQuantity: number;
  returnedQuantity: number;
  netSoldQuantity: number;
  grossSalesAmount: number;
  returnedAmount: number;
  netSalesAmount: number;
  invoiceCount: number;
  salesPercentage: number;
}

export interface ProductPerformanceSummaryDto {
  totalProductsSold: number;
  totalQuantitySold: number;
  totalSalesValue: number;
  totalCostOfGoodsSold: number;
  totalGrossProfit: number;
  overallProfitMarginPercentage: number;
}

export interface ProductPerformanceReportDto {
  summary: ProductPerformanceSummaryDto;
  pagedRows: PagedResult<ProductPerformanceRowDto>;
}

export interface SalesReportRowDto {
  invoiceId: number;
  invoiceNumber: string;
  invoiceDate: string;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  representativeId?: number | null;
  representativeNameAr?: string | null;
  representativeNameEn?: string | null;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  paymentType: number;
  goodsSubtotal: number;
  discountAmount: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
  paymentStatus: string;
  status: number;
}

export interface SalesReportSummaryDto {
  totalInvoicesCount: number;
  totalGoodsSubtotal: number;
  totalDiscounts: number;
  totalTaxAmount: number;
  totalGrandTotal: number;
  totalPaidAmount: number;
  totalRemainingAmount: number;
  totalReturnsAmount: number;
  netSalesRevenue: number;
}

export interface SalesReportDto {
  summary: SalesReportSummaryDto;
  pagedRows: PagedResult<SalesReportRowDto>;
}

export interface PurchasesReportRowDto {
  invoiceId: number;
  invoiceNumber: string;
  invoiceDate: string;
  supplierCode: string;
  supplierNameAr: string;
  supplierNameEn: string;
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  paymentType: number;
  netGoodsTotal: number;
  totalExpenses: number;
  taxAmount: number;
  grandTotal: number;
  paidAmount: number;
  remainingAmount: number;
  status: number;
  paymentStatus: string;
}

export interface PurchasesReportSummaryDto {
  totalInvoicesCount: number;
  totalNetGoods: number;
  totalExpenses: number;
  totalTaxAmount: number;
  totalGrandTotal: number;
  totalPaidAmount: number;
  totalRemainingAmount: number;
  totalReturnsAmount: number;
  netPurchasesTotal: number;
}

export interface PurchasesReportDto {
  summary: PurchasesReportSummaryDto;
  pagedRows: PagedResult<PurchasesReportRowDto>;
}

export interface InventoryReportRowDto {
  warehouseId: number;
  warehouseCode: string;
  warehouseNameAr: string;
  warehouseNameEn: string;
  warehouseType: number;
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  categoryNameAr?: string | null;
  categoryNameEn?: string | null;
  baseUnitNameAr?: string | null;
  baseUnitNameEn?: string | null;
  availableQuantity: number;
  damagedQuantity: number;
  expiredQuantity: number;
  reservedQuantity: number;
  totalQuantity: number;
  averageCost: number;
  totalStockValue: number;
}

export interface InventoryReportSummaryDto {
  totalItemsCount: number;
  totalWarehousesCount: number;
  totalAvailableQuantity: number;
  totalDamagedQuantity: number;
  totalExpiredQuantity: number;
  totalReservedQuantity: number;
  totalQuantity: number;
  totalStockValue: number;
}

export interface InventoryReportDto {
  summary: InventoryReportSummaryDto;
  pagedRows: PagedResult<InventoryReportRowDto>;
}

export enum PartyType {
  Customer = 1,
  Supplier = 2,
}

export interface PartyBalanceReportRowDto {
  partyId: number;
  partyCode: string;
  partyNameAr: string;
  partyNameEn: string;
  phone?: string | null;
  areaNameAr?: string | null;
  areaNameEn?: string | null;
  openingBalance: number;
  periodDebits: number;
  periodCredits: number;
  periodNetChange: number;
  closingBalance: number;
}

export interface PartyBalanceReportSummaryDto {
  totalParties: number;
  totalOpeningBalance: number;
  totalPeriodDebits: number;
  totalPeriodCredits: number;
  totalClosingBalance: number;
}

export interface PartyBalanceReportDto {
  summary: PartyBalanceReportSummaryDto;
  pagedRows: PagedResult<PartyBalanceReportRowDto>;
}

export interface CashAndBankAccountSummaryDto {
  accountNameAr: string;
  accountNameEn: string;
  accountType: PaymentAccountType;
  bankAccountId?: number | null;
  currentBalance: number;
}

export interface CashAndBankTransactionRowDto {
  transactionId: number;
  transactionDate: string;
  accountNameAr: string;
  accountNameEn: string;
  transactionType: FinancialTransactionType;
  direction: FinancialTransactionDirection;
  amount: number;
  signedAmount: number;
  balanceAfter: number;
  referenceNumber: string;
  relatedPartyNameAr?: string | null;
  relatedPartyNameEn?: string | null;
  notes?: string | null;
}

export interface CashAndBankReportSummaryDto {
  totalOpeningBalance: number;
  totalInflows: number;
  totalOutflows: number;
  netMovement: number;
  totalClosingBalance: number;
  accountBalances: CashAndBankAccountSummaryDto[];
}

export interface CashAndBankReportDto {
  summary: CashAndBankReportSummaryDto;
  pagedTransactions: PagedResult<CashAndBankTransactionRowDto>;
}

export interface ExpensesReportRowDto {
  expenseId: number;
  expenseNumber: string;
  expenseDate: string;
  categoryId: number;
  categoryNameAr: string;
  categoryNameEn: string;
  classification: ExpenseClassification;
  amount: number;
  paymentMethod?: PaymentMethod | null;
  accountNameAr: string;
  accountNameEn: string;
  beneficiary: string;
  notes?: string | null;
  sourceType?: OperatingExpenseSourceType;
  sourceId?: number;
  accountType?: PaymentAccountType | null;
  vehicleId?: number | null;
  vehiclePlateNumber?: string | null;
  status?: DocumentStatus;
}

export interface ExpenseCategorySummaryDto {
  categoryId: number;
  categoryNameAr: string;
  categoryNameEn: string;
  count: number;
  totalAmount: number;
  percentageOfTotal: number;
  sourceType?: OperatingExpenseSourceType;
}

export interface ExpensesReportSummaryDto {
  totalCount: number;
  totalOperatingExpenses: number;
  totalPurchaseInventoryExpenses: number;
  totalExpenses: number;
  categoryBreakdown: ExpenseCategorySummaryDto[];
  cashAmount?: number;
  bankAmount?: number;
  otherSourceAmount?: number;
  operatingExpensesCount?: number;
  expenseVouchersCount?: number;
  vehicleExpensesCount?: number;
}

export interface ExpensesReportResponseDto {
  summary: ExpensesReportSummaryDto;
  pagedRows: PagedResult<ExpensesReportRowDto>;
}

export enum MasterDataSummaryType {
  Customer = 1,
  Supplier = 2,
  Representative = 3,
  Product = 4,
  Warehouse = 5,
}

export interface MasterDataSummaryMetricCardDto {
  labelAr: string;
  labelEn: string;
  value: string;
  subtextAr?: string | null;
  subtextEn?: string | null;
}

export interface MasterDataSummaryRowDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  detail1: string;
  detail2: string;
  detail3: string;
  metricValue1: number;
  metricValue2: number;
  isActive: boolean;
}

export interface MasterDataSummaryReportDto {
  summaryType: MasterDataSummaryType;
  metricCards: MasterDataSummaryMetricCardDto[];
  pagedRows: PagedResult<MasterDataSummaryRowDto>;
}

export enum NonSellingReportType {
  NotSoldDuringPeriod = 1,
  NeverSold = 2,
}

export interface NonSellingProductsFilterRequest {
  fromDate?: string;
  toDate?: string;
  categoryId?: number;
  warehouseId?: number;
  isActive?: boolean;
  reportType?: NonSellingReportType;
  pageNumber?: number;
  pageSize?: number;
}

export interface NonSellingProductRowDto {
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  categoryNameAr?: string | null;
  categoryNameEn?: string | null;
  baseUnitNameAr?: string | null;
  baseUnitNameEn?: string | null;
  currentStock: number;
  lastSaleDate?: string | null;
  lastSalePrice?: number | null;
}

export interface NonSellingProductsSummaryDto {
  totalNonSellingProducts: number;
  totalCurrentStock: number;
}

export interface NonSellingProductsReportDto {
  summary: NonSellingProductsSummaryDto;
  pagedRows: PagedResult<NonSellingProductRowDto>;
}

export interface VehiclePerformanceFilterRequest {
  vehicleId: number;
  fromDate?: string;
  toDate?: string;
  expenseType?: VehicleExpenseCategoryType;
  pageNumber?: number;
  pageSize?: number;
}

export interface VehicleResponsiblePersonPeriodDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  type: ResponsiblePersonType;
  startDate: string;
  endDate?: string | null;
  isCurrent: boolean;
}

export interface VehicleCategoryExpenseSummaryDto {
  categoryType: VehicleExpenseCategoryType;
  categoryNameAr: string;
  categoryNameEn: string;
  totalAmount: number;
  expenseCount: number;
  percentageOfTotal: number;
}

export interface VehiclePerformanceSummaryDto {
  vehicleId: number;
  plateNumber: string;
  make: string;
  model: string;
  manufacturingYear: number;
  currentOdometerReading: number;
  status: string;
  currentResponsiblePersonNameAr?: string | null;
  currentResponsiblePersonNameEn?: string | null;
  currentResponsiblePersonCode?: string | null;
  currentResponsiblePersonType?: ResponsiblePersonType | null;
  hasMultipleResponsiblePersonsDuringPeriod: boolean;
  responsiblePersonsDuringPeriod: VehicleResponsiblePersonPeriodDto[];
  totalExpenses: number;
  totalExpenseCount: number;
  categorySummaries: VehicleCategoryExpenseSummaryDto[];
}

export interface VehicleExpenseDetailRowDto {
  expenseId: number;
  expenseNumber: string;
  expenseDate: string;
  categoryType: VehicleExpenseCategoryType;
  categoryNameAr: string;
  categoryNameEn: string;
  description: string;
  responsiblePersonCode: string;
  responsiblePersonNameAr: string;
  responsiblePersonNameEn: string;
  responsiblePersonType: ResponsiblePersonType;
  amount: number;
  odometerReading: number;
  fuelLiters?: number | null;
  pricePerLiter?: number | null;
  receiptNumber?: string | null;
  supplierName?: string | null;
}

export interface VehiclePerformanceReportDto {
  summary: VehiclePerformanceSummaryDto;
  pagedRows: PagedResult<VehicleExpenseDetailRowDto>;
}

export interface CustomersWithoutCollectionsFilterRequest {
  fromDate?: string;
  toDate?: string;
  representativeId?: number;
  sortBy?: string;
  sortDescending?: boolean;
  pageNumber?: number;
  pageSize?: number;
}

export interface CustomersWithoutCollectionsSummaryDto {
  totalCustomersCount: number;
  totalOutstandingBalance: number;
  representativeCode?: string | null;
  representativeNameAr?: string | null;
  representativeNameEn?: string | null;
}

export interface CustomerWithoutCollectionRowDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  salesRepresentativeId?: number | null;
  salesRepresentativeCode?: string | null;
  salesRepresentativeNameAr?: string | null;
  salesRepresentativeNameEn?: string | null;
  lastCollectionDate?: string | null;
  currentOutstandingBalance: number;
}

export interface CustomersWithoutCollectionsReportDto {
  summary: CustomersWithoutCollectionsSummaryDto;
  pagedRows: PagedResult<CustomerWithoutCollectionRowDto>;
}

export interface InactiveCustomersFilterRequest {
  inactivityDays?: number;
  representativeId?: number;
  sortBy?: string;
  sortDescending?: boolean;
  pageNumber?: number;
  pageSize?: number;
}

export interface InactiveCustomersSummaryDto {
  totalCustomersCount: number;
  totalOutstandingBalance: number;
  inactivityDays: number;
  representativeCode?: string | null;
  representativeNameAr?: string | null;
  representativeNameEn?: string | null;
}

export interface InactiveCustomerRowDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  salesRepresentativeId?: number | null;
  salesRepresentativeCode?: string | null;
  salesRepresentativeNameAr?: string | null;
  salesRepresentativeNameEn?: string | null;
  lastSaleDate?: string | null;
  lastCollectionDate?: string | null;
  lastActivityDate?: string | null;
  daysSinceLastActivity?: number | null;
  currentOutstandingBalance: number;
}

export interface InactiveCustomersReportDto {
  summary: InactiveCustomersSummaryDto;
  pagedRows: PagedResult<InactiveCustomerRowDto>;
}

export interface NewCustomersByRepresentativeSummaryItemDto {
  representativeId: number;
  representativeCode: string;
  representativeNameAr: string;
  representativeNameEn: string;
  newCustomersCount: number;
}

export interface NewCustomersByRepresentativeSummaryDto {
  totalNewCustomersCount: number;
  financialYear: number;
  periodStartDate: string;
  periodEndDate: string;
  representativeId?: number | null;
  representativeCode?: string | null;
  representativeNameAr?: string | null;
  representativeNameEn?: string | null;
  representativeBreakdown: NewCustomersByRepresentativeSummaryItemDto[];
}

export interface NewCustomersByRepresentativeRowDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  acquisitionRepresentativeId: number;
  acquisitionRepresentativeCode: string;
  acquisitionRepresentativeNameAr: string;
  acquisitionRepresentativeNameEn: string;
  currentRepresentativeId?: number | null;
  currentRepresentativeNameAr?: string | null;
  currentRepresentativeNameEn?: string | null;
  customerCreatedAtUtc: string;
  acquisitionDate: string;
}

export interface NewCustomersByRepresentativeReportDto {
  summary: NewCustomersByRepresentativeSummaryDto;
  pagedRows: PagedResult<NewCustomersByRepresentativeRowDto>;
}

export interface AnalyticsFilterRequest {
  fromDate?: string;
  toDate?: string;
  warehouseId?: number;
  financialYear?: number;
}

export interface DashboardKpisDto {
  totalSales: number;
  grossSales: number;
  salesReturns: number;
  costOfGoodsSold: number;
  grossProfit: number;
  grossProfitMargin: number;
  operatingExpenses: number;
  netProfit: number;
  netProfitMargin: number;
  customerReceivables: number;
  supplierPayables: number;
  inventoryValue: number;
  cashTreasuryBalance: number;
  bankBalances: number;
  totalLiquidity: number;
  invoicesCount: number;
  periodStartDate: string;
  periodEndDate: string;
  assignedCollections?: number;
  unassignedCollections?: number;
  totalCollections?: number;
  areOperatingExpensesCompanyWide?: boolean;
}

export interface MonthlyTrendPointDto {
  monthKey: string;
  monthNameAr: string;
  monthNameEn: string;
  salesAmount: number;
  purchasesAmount: number;
  costOfGoodsSold: number;
  grossProfit: number;
  operatingExpenses: number;
  netProfit: number;
}

export interface TopRepresentativeDto {
  representativeId: number;
  representativeCode: string;
  representativeNameAr: string;
  representativeNameEn: string;
  salesAmount: number;
  collectionsAmount: number;
  returnsAmount: number;
  customerReceivables: number;
  invoicesCount: number;
  contributionPercentage: number;
}

export interface TopCustomerDto {
  customerId: number;
  customerCode: string;
  customerNameAr: string;
  customerNameEn: string;
  salesAmount: number;
  invoicesCount: number;
  averageInvoiceValue: number;
  currentReceivable: number;
  creditLimit: number;
  creditUtilizationPercentage: number;
  contributionPercentage: number;
  abcClassification: string;
}

export interface TopProductDto {
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  categoryNameAr: string;
  categoryNameEn: string;
  quantitySold: number;
  salesValue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  profitMarginPercentage: number;
  ranking: number;
}

export interface CategorySalesBreakdownDto {
  categoryId: number;
  categoryNameAr: string;
  categoryNameEn: string;
  salesValue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  profitMarginPercentage: number;
  contributionPercentage: number;
}

export interface WarehouseSalesBreakdownDto {
  warehouseId: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
  salesValue: number;
  invoicesCount: number;
  inventoryValue: number;
  contributionPercentage: number;
}

export interface AnalyticsExpenseCategoryBreakdownDto {
  categoryId: number;
  categoryNameAr: string;
  categoryNameEn: string;
  totalAmount: number;
  expensesCount: number;
  contributionPercentage: number;
  sourceType?: OperatingExpenseSourceType;
}

export interface SlowMovingProductDto {
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  categoryNameAr: string;
  categoryNameEn: string;
  quantityOnHand: number;
  averageCost: number;
  stockValue: number;
  quantitySoldInPeriod: number;
  daysWithoutSale: number;
}

export interface NearExpiryBatchDto {
  productId: number;
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  batchNumber: string;
  expirationDate?: string;
  daysUntilExpiry: number;
  quantityOnHand: number;
  stockValue: number;
  warehouseNameAr: string;
  warehouseNameEn: string;
}

export interface InventoryAnalysisDto {
  totalInventoryValue: number;
  totalItemsCount: number;
  availableQuantity: number;
  damagedQuantity: number;
  damagedValue: number;
  expiredQuantity: number;
  expiredValue: number;
  nearExpiryQuantity: number;
  nearExpiryValue: number;
  slowMovingItemsCount: number;
  slowMovingStockValue: number;
  stockTurnoverRatio: number;
  daysSalesOfInventory: number;
  slowMovingProducts: SlowMovingProductDto[];
  nearExpiryBatches: NearExpiryBatchDto[];
}

export interface CustomerCreditRiskDto {
  totalCreditLimitGranted: number;
  totalReceivablesUtilized: number;
  totalAvailableCredit: number;
  overallCreditUtilizationPercentage: number;
  customersOverCreditLimitCount: number;
  customersNearCreditLimitCount: number;
  highRiskCustomers: TopCustomerDto[];
}

export interface DashboardAnalyticsDto {
  filter: AnalyticsFilterRequest;
  kpis: DashboardKpisDto;
  monthlyTrends: MonthlyTrendPointDto[];
  topRepresentatives: TopRepresentativeDto[];
  topCustomers: TopCustomerDto[];
  topProducts: TopProductDto[];
  lowPerformingProducts: TopProductDto[];
  categorySales: CategorySalesBreakdownDto[];
  warehouseSales: WarehouseSalesBreakdownDto[];
  expenseBreakdown: AnalyticsExpenseCategoryBreakdownDto[];
  inventoryAnalysis: InventoryAnalysisDto;
  customerCreditRisk: CustomerCreditRiskDto;
}

export type NotificationCategory = 1 | 2 | 3 | 4 | 5;
export type NotificationType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12;
export type NotificationSeverity = 1 | 2 | 3;

export interface NotificationDto {
  id: number;
  category: NotificationCategory;
  type: NotificationType;
  severity: NotificationSeverity;
  titleAr: string;
  titleEn: string;
  descriptionAr: string;
  descriptionEn: string;
  timestampUtc: string;
  warehouseId?: number | null;
  warehouseNameAr?: string | null;
  warehouseNameEn?: string | null;
  requiredPermission?: string | null;
  targetUserId?: number | null;
  entityType?: string | null;
  entityId?: string | null;
  referenceNumber?: string | null;
  isRead: boolean;
  readAtUtc?: string | null;
}

export interface NotificationFilterRequest {
  category?: NotificationCategory | null;
  type?: NotificationType | null;
  severity?: NotificationSeverity | null;
  isRead?: boolean | null;
  warehouseId?: number | null;
  searchTerm?: string | null;
  pageNumber?: number;
  pageSize?: number;
}

export interface NotificationSummaryDto {
  totalUnreadCount: number;
  inventoryUnreadCount: number;
  customerFinancialUnreadCount: number;
  supplierFinancialUnreadCount: number;
  backupUnreadCount: number;
  criticalCount: number;
}

export interface NotificationSettingsDto {
  enableInventoryNotifications: boolean;
  enableCustomerFinancialNotifications: boolean;
  enableSupplierFinancialNotifications: boolean;
  enableBackupNotifications: boolean;
  notifyStockBelowMinimum: boolean;
  notifyStockZero: boolean;
  notifyProductNearExpiration: boolean;
  notifyProductExpired: boolean;
  defaultMinimumStockThreshold: number;
  expiryWarningDays: number;
  notifyCustomerPaymentOverdue: boolean;
  notifyCustomerPaymentDueSoon: boolean;
  notifyCustomerCreditLimitWarning: boolean;
  customerPaymentDueSoonDays: number;
  notifySupplierPaymentDue: boolean;
  notifySupplierPayableReminder: boolean;
  supplierPaymentDueSoonDays: number;
  notifyBackupReminder: boolean;
  backupReminderDays: number;
  lastBackupAtUtc?: string | null;
  notificationRefreshMinutes: number;
}

export interface UpdateNotificationSettingsRequest {
  enableInventoryNotifications: boolean;
  enableCustomerFinancialNotifications: boolean;
  enableSupplierFinancialNotifications: boolean;
  enableBackupNotifications: boolean;
  notifyStockBelowMinimum: boolean;
  notifyStockZero: boolean;
  notifyProductNearExpiration: boolean;
  notifyProductExpired: boolean;
  defaultMinimumStockThreshold: number;
  expiryWarningDays: number;
  notifyCustomerPaymentOverdue: boolean;
  notifyCustomerPaymentDueSoon: boolean;
  notifyCustomerCreditLimitWarning: boolean;
  customerPaymentDueSoonDays: number;
  notifySupplierPaymentDue: boolean;
  notifySupplierPayableReminder: boolean;
  supplierPaymentDueSoonDays: number;
  notifyBackupReminder: boolean;
  backupReminderDays: number;
  notificationRefreshMinutes: number;
}

// ==========================================
// System Operations Interfaces (Prompt 14)
// ==========================================

export enum SystemDocumentType {
  SalesInvoice = 1,
  PurchaseInvoice = 2,
  SalesReturn = 3,
  PurchaseReturn = 4,
  GoodsReceipt = 5,
  GoodsIssue = 6,
  WarehouseTransfer = 7,
  StockAdjustment = 8,
  Expense = 9,
  ReceiptVoucher = 10,
  PaymentVoucher = 11,
  InventoryOpening = 12,
  FinancialOpening = 13
}

export interface DocumentSequenceDto {
  id: number;
  documentType: SystemDocumentType;
  documentTypeNameAr: string;
  documentTypeNameEn: string;
  year: number;
  lastSequence: number;
  prefix: string;
  digits: number;
  includeYear: boolean;
  nextNumberPreview: string;
  lastAssignedAtUtc: string;
  rowVersion: string;
}

export interface UpdateDocumentSequenceRequest {
  prefix: string;
  digits: number;
  includeYear: boolean;
  nextSequence?: number | null;
}

export interface AuditLogDto {
  id: number;
  userId?: number | null;
  username?: string | null;
  action: string;
  entityName: string;
  entityId: string;
  oldValuesJson?: string | null;
  newValuesJson?: string | null;
  correlationId?: string | null;
  timestampUtc: string;
}

export interface AuditLogFilterRequest {
  pageNumber: number;
  pageSize: number;
  action?: string | null;
  entityName?: string | null;
  entityId?: string | null;
  username?: string | null;
  fromDate?: string | null;
  toDate?: string | null;
  search?: string | null;
}

export enum BackupStatus {
  InProgress = 1,
  Success = 2,
  Failed = 3
}

export interface BackupRecordDto {
  id: number;
  fileName: string;
  filePath: string;
  fileSizeBytes: number;
  formattedFileSize: string;
  status: BackupStatus;
  errorMessage?: string | null;
  isAutomated: boolean;
  notes?: string | null;
  createdAtUtc: string;
  createdBy?: string | null;
  completedAtUtc?: string | null;
}

export interface CreateBackupRequest {
  customDestinationPath?: string | null;
  notes?: string | null;
}

export interface RestoreBackupRequest {
  backupFilePath: string;
  confirmationText: string;
}

export interface BackupSummaryDto {
  totalBackups: number;
  lastBackupDateUtc?: string | null;
  lastBackupFileName?: string | null;
  lastBackupStatus?: BackupStatus | null;
  configuredBackupPath: string;
  isAutomatedReminderActive: boolean;
  reminderDays: number;
}

export enum FinancialPeriodStatus {
  Open = 1,
  Closed = 2
}

export interface FinancialPeriodDto {
  id: number;
  year: number;
  nameAr: string;
  nameEn: string;
  startDate: string;
  endDate: string;
  status: FinancialPeriodStatus;
  closedAtUtc?: string | null;
  closedBy?: string | null;
  closingNotes?: string | null;
  totalSalesRevenue: number;
  totalSalesReturns: number;
  netSalesRevenue: number;
  totalCostOfGoodsSold: number;
  totalGrossProfit: number;
  totalExpenses: number;
  netProfit: number;
  endingReceivablesBalance: number;
  endingPayablesBalance: number;
  endingStockValuation: number;
  endingTreasuryBalance: number;
  endingBankBalance: number;
  createdAtUtc: string;
}

export interface PendingDocumentDto {
  documentType: string;
  documentId: number;
  documentNumber: string;
  documentDate: string;
  status: string;
  partyOrWarehouse: string;
  amount: number;
}

export interface ClosingWarningDto {
  warningType: string;
  referenceNumber: string;
  messageAr: string;
  messageEn: string;
  date?: string | null;
  amount?: number | null;
}

export interface PreCloseValidationResultDto {
  periodYear: number;
  startDate: string;
  endDate: string;
  isEligibleToClose: boolean;
  pendingDocuments: PendingDocumentDto[];
  previewTotalSales: number;
  previewTotalReturns: number;
  previewNetSales: number;
  previewTotalExpenses: number;
  previewEndingReceivables: number;
  previewEndingPayables: number;
  previewEndingStockValuation: number;
  previewCashLiquidity: number;
  previewBankLiquidity: number;
  warnings?: ClosingWarningDto[] | null;
}

export interface CloseFinancialPeriodRequest {
  periodId: number;
  closingNotes?: string | null;
  confirmationText: string;
}

export interface FinancialVoucherSummaryDto {
  totalCount: number;
  totalAmount: number;
}

// --- Employees ---
export interface EmployeeDto {
  id: number;
  code: string;
  nameAr: string;
  nameEn: string;
  jobTitle: string;
  department?: string | null;
  phone?: string | null;
  email?: string | null;
  nationalId?: string | null;
  userId?: number | null;
  username?: string | null;
  isActive: boolean;
  createdAtUtc: string;
  rowVersion: string;
}

export interface EmployeeFilterRequest {
  search?: string | null;
  isActive?: boolean | null;
  department?: string | null;
  pageNumber: number;
  pageSize: number;
  sortBy?: string | null;
  sortDescending?: boolean;
}

export interface CreateEmployeeRequest {
  code: string;
  nameAr: string;
  nameEn: string;
  jobTitle: string;
  department?: string | null;
  phone?: string | null;
  email?: string | null;
  nationalId?: string | null;
  userId?: number | null;
  isActive: boolean;
}

export interface UpdateEmployeeRequest {
  nameAr: string;
  nameEn: string;
  jobTitle: string;
  department?: string | null;
  phone?: string | null;
  email?: string | null;
  nationalId?: string | null;
  userId?: number | null;
  isActive: boolean;
  rowVersion: string;
}

// --- Vehicles & Custody ---
export enum VehicleStatus {
  Active = 1,
  Inactive = 2,
  UnderMaintenance = 3,
  OutOfService = 4,
  Sold = 5
}

export enum ResponsiblePersonType {
  SalesRepresentative = 1,
  Employee = 2
}

export enum VehicleExpenseCategoryType {
  Fuel = 1,
  OilsAndFilters = 2,
  MaintenanceAndRepairs = 3,
  Tires = 4,
  WashingAndCleaning = 5,
  LicensingAndInsurance = 6,
  TrafficFines = 7,
  Other = 8
}

export enum WeeklyCustodyStatus {
  Active = 1,
  Settled = 2,
  Cancelled = 3
}

export enum CustodySettlementAction {
  Balanced = 0,
  CustodySupplement = 1,
  CarryForward = 2,
  ReturnToTreasury = 3
}

export enum OdometerReadingSource {
  ManualReading = 1,
  Expense = 2,
  Handover = 3,
  Return = 4,
  Correction = 5
}

export interface VehicleDto {
  id: number;
  plateNumber: string;
  make: string;
  model: string;
  manufacturingYear: number;
  purchaseDate?: string | null;
  purchaseCost: number;
  chassisNumber?: string | null;
  engineNumber?: string | null;
  currentOdometerReading: number;
  status: VehicleStatus;
  weeklyCustodyTarget: number;
  currentAssignmentId?: number | null;
  currentResponsiblePersonType?: ResponsiblePersonType | null;
  currentResponsiblePersonId?: number | null;
  currentResponsiblePersonNameAr?: string | null;
  currentResponsiblePersonNameEn?: string | null;
  notes?: string | null;
  createdAtUtc: string;
  rowVersion: string;
}

export interface VehicleDetailDto extends VehicleDto {
  currentAssignment?: VehicleAssignmentDto | null;
  activeCustodyBalance: number;
  totalApprovedExpenses: number;
}

export interface VehicleAssignmentDto {
  id: number;
  vehicleId: number;
  vehiclePlateNumber?: string | null;
  responsiblePersonType: ResponsiblePersonType;
  responsiblePersonId: number;
  responsiblePersonNameAr?: string | null;
  responsiblePersonNameEn?: string | null;
  assignmentStartDate: string;
  assignmentEndDate?: string | null;
  odometerAtHandover: number;
  odometerAtReturn?: number | null;
  vehicleConditionAtHandover?: string | null;
  vehicleConditionAtReturn?: string | null;
  isActive: boolean;
  notes?: string | null;
  createdAtUtc: string;
  rowVersion: string;
}

export interface AssignVehicleRequest {
  vehicleId: number;
  responsiblePersonType: ResponsiblePersonType;
  responsiblePersonId: number;
  assignmentStartDate: string;
  odometerAtHandover: number;
  vehicleConditionAtHandover?: string | null;
  notes?: string | null;
}

export interface EndVehicleAssignmentRequest {
  assignmentId: number;
  endDate: string;
  odometerAtReturn: number;
  vehicleConditionAtReturn?: string | null;
  notes?: string | null;
}

export interface VehicleExpenseDto {
  id: number;
  expenseNumber: string;
  expenseDate: string;
  vehicleId: number;
  vehiclePlateNumber?: string | null;
  responsiblePersonType: ResponsiblePersonType;
  responsiblePersonId: number;
  responsiblePersonNameAr?: string | null;
  responsiblePersonNameEn?: string | null;
  categoryType: VehicleExpenseCategoryType;
  amount: number;
  odometerReading: number;
  fuelLiters?: number | null;
  pricePerLiter?: number | null;
  supplierName?: string | null;
  receiptNumber?: string | null;
  description: string;
  notes?: string | null;
  status: DocumentStatus;
  weeklyCustodyId?: number | null;
  approvedAtUtc?: string | null;
  approvedBy?: string | null;
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  createdAtUtc: string;
  rowVersion: string;
  vehicleAssignmentId?: number | null;
}

export interface CreateVehicleExpenseRequest {
  vehicleId: number;
  expenseDate: string;
  categoryType: VehicleExpenseCategoryType;
  amount: number;
  odometerReading: number;
  fuelLiters?: number | null;
  pricePerLiter?: number | null;
  supplierName?: string | null;
  receiptNumber?: string | null;
  description: string;
  notes?: string | null;
  vehicleAssignmentId?: number | null;
}

export interface UpdateVehicleExpenseRequest {
  expenseDate: string;
  categoryType: VehicleExpenseCategoryType;
  amount: number;
  odometerReading: number;
  fuelLiters?: number | null;
  pricePerLiter?: number | null;
  supplierName?: string | null;
  receiptNumber?: string | null;
  description: string;
  notes?: string | null;
  rowVersion: string;
  vehicleAssignmentId?: number | null;
}

export interface VehicleWeeklyCustodyDto {
  id: number;
  vehicleId: number;
  vehiclePlateNumber?: string | null;
  responsiblePersonType: ResponsiblePersonType;
  responsiblePersonId: number;
  responsiblePersonNameAr?: string | null;
  responsiblePersonNameEn?: string | null;
  weekStartDate: string;
  weekEndDate: string;
  carriedForwardFromPreviousWeek: number;
  disbursedAmount: number;
  totalAvailableFunds: number;
  totalApprovedExpenses: number;
  balanceDifference: number;
  custodySupplementAmount: number;
  returnedAmount: number;
  carriedForwardToNextWeekAmount: number;
  status: WeeklyCustodyStatus;
  disbursementTransactionId?: number | null;
  supplementTransactionId?: number | null;
  returnTransactionId?: number | null;
  disbursedAtUtc: string;
  disbursedBy: string;
  settledAtUtc?: string | null;
  settledBy?: string | null;
  notes?: string | null;
  rowVersion: string;
  carriedForwardFromCustodyId?: number | null;
  consumedByCustodyId?: number | null;
  liveApprovedExpenses?: number;
  liveRemainingBalance?: number;
  handoverCount?: number;
  initialAssignmentId?: number | null;
}

export interface VehicleCustodyHandoverDto {
  id: number;
  custodyId: number;
  vehicleId: number;
  vehiclePlateNumber?: string | null;
  previousResponsiblePersonType: ResponsiblePersonType;
  previousResponsiblePersonId: number;
  previousResponsiblePersonNameAr?: string | null;
  previousResponsiblePersonNameEn?: string | null;
  newResponsiblePersonType: ResponsiblePersonType;
  newResponsiblePersonId: number;
  newResponsiblePersonNameAr?: string | null;
  newResponsiblePersonNameEn?: string | null;
  handoverDate: string;
  handedOverAtUtc: string;
  handedOverBy: string;
  previousAssignmentId?: number | null;
  newAssignmentId: number;
  balanceAtHandover: number;
  notes?: string | null;
}

export interface HandoverCustodyRequest {
  weeklyCustodyId: number;
  newResponsiblePersonType: ResponsiblePersonType;
  newResponsiblePersonId: number;
  handoverDate: string;
  odometerAtHandover: number;
  vehicleConditionAtHandover?: string | null;
  notes?: string | null;
  rowVersion: string;
}

export interface WeeklyCustodyPreviewDto {
  vehicleId: number;
  plateNumber: string;
  responsiblePersonType?: ResponsiblePersonType | null;
  responsiblePersonId?: number | null;
  responsiblePersonNameAr?: string | null;
  responsiblePersonNameEn?: string | null;
  weekStartDate: string;
  weekEndDate: string;
  carriedForwardFromPreviousWeek: number;
  disbursedAmount: number;
  totalAvailableFunds: number;
  totalApprovedExpenses: number;
  balanceDifference: number;
  approvedExpensesCount: number;
  recommendedAction: CustodySettlementAction;
  disbursedAtUtc?: string;
  carriedForwardFromCustodyId?: number | null;
}

export interface DisburseWeeklyCustodyRequest {
  vehicleId: number;
  weekStartDate: string;
  disbursedAmount: number;
  notes?: string | null;
}

export interface SettleWeeklyCustodyRequest {
  weeklyCustodyId: number;
  action: CustodySettlementAction;
  notes?: string | null;
  rowVersion: string;
}

export interface CancelWeeklyCustodySettlementRequest {
  weeklyCustodyId: number;
  reason: string;
  rowVersion: string;
}

export interface VehicleOdometerLogDto {
  id: number;
  vehicleId: number;
  vehiclePlateNumber?: string | null;
  readingDate: string;
  reading: number;
  readingSource: OdometerReadingSource;
  referenceType?: string | null;
  referenceId?: number | null;
  notes?: string | null;
  isCorrection: boolean;
  correctionReason?: string | null;
  correctedAtUtc?: string | null;
  correctedBy?: string | null;
  createdAtUtc: string;
}

export interface RecordOdometerReadingRequest {
  vehicleId: number;
  readingDate: string;
  reading: number;
  notes?: string | null;
}

export interface CorrectOdometerReadingRequest {
  logId: number;
  correctedReading: number;
  correctionReason: string;
}

export interface VehicleExpenseReportRowDto {
  vehicleId: number;
  plateNumber: string;
  makeModel: string;
  fuelTotal: number;
  maintenanceTotal: number;
  oilsTotal: number;
  tiresTotal: number;
  otherTotal: number;
  grandTotalExpenses: number;
  distanceTraveledKm: number;
  costPerKm: number;
  totalFuelLiters: number;
  averageKmPerLiter: number;
}

export interface VehicleSummaryKpiDto {
  totalVehiclesCount: number;
  activeVehiclesCount: number;
  totalWeeklyCustodyActive: number;
  totalMonthlyExpenses: number;
}


