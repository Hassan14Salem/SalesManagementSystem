using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Financial;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class FinancialTests
{
    [Fact]
    public void CashTreasury_ApplyMovement_AllowsPositiveAndZero_RejectsNegative()
    {
        var treasury = CashTreasury.CreateDefault();
        treasury.ApplyMovement(1000m);
        Assert.Equal(1000m, treasury.CurrentBalance);

        treasury.ApplyMovement(-1000m);
        Assert.Equal(0m, treasury.CurrentBalance);

        Assert.Throws<DomainException>(() => treasury.ApplyMovement(-0.01m));
        Assert.Equal(0m, treasury.CurrentBalance);
    }

    [Fact]
    public void BankAccount_ApplyMovement_AllowsOverdraftBalance()
    {
        var bank = new BankAccount
        {
            Code = "BNK-01",
            BankNameAr = "البنك التجاري",
            BankNameEn = "Commercial Bank",
            AccountNumber = "123456789"
        };

        bank.ApplyMovement(500m);
        bank.ApplyMovement(-850.25m);

        Assert.Equal(-350.25m, bank.CurrentBalance);
    }

    [Fact]
    public void FinancialVoucher_DomainTransitions_EnforceDraftApprovalAndCancellationReason()
    {
        var voucher = new FinancialVoucher
        {
            VoucherNumber = "FV-TEST-01",
            VoucherType = FinancialVoucherType.ExpensePayment,
            Amount = 250m
        };

        voucher.EnsureDraft();
        Assert.Throws<DomainException>(() => voucher.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Not approved yet"));

        voucher.MarkApproved(DateTimeOffset.UtcNow, "admin");
        Assert.Equal(DocumentStatus.Approved, voucher.Status);
        Assert.Throws<DomainException>(() => voucher.EnsureDraft());
        Assert.Throws<DomainException>(() => voucher.MarkApproved(DateTimeOffset.UtcNow, "admin"));
        Assert.Throws<DomainException>(() => voucher.MarkCancelled(DateTimeOffset.UtcNow, "admin", "   "));

        voucher.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Entered with wrong category");
        Assert.Equal(DocumentStatus.Cancelled, voucher.Status);
        Assert.Equal("Entered with wrong category", voucher.CancellationReason);
        Assert.Throws<DomainException>(() => voucher.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Double cancel"));
    }

    [Fact]
    public void FinancialVoucherValidator_EnforcesRulesPerVoucherType()
    {
        var validator = new CreateFinancialVoucherRequestValidator();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // CustomerCollection missing CustomerId, AccountType, BankAccountId when BankAccount
        var invalidCollection = new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 200m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, null, null, null, null, null,
            null, null, null, null, "Collection test", null);
        var resCol = validator.Validate(invalidCollection);
        Assert.False(resCol.IsValid);
        Assert.Contains(resCol.Errors, e => e.PropertyName == nameof(CreateFinancialVoucherRequest.BankAccountId));
        Assert.Contains(resCol.Errors, e => e.PropertyName == nameof(CreateFinancialVoucherRequest.CustomerId));

        // AccountTransfer rejecting identical MainCashTreasury -> MainCashTreasury and BankA -> BankA
        var identicalCashTransfer = new CreateFinancialVoucherRequest(
            FinancialVoucherType.AccountTransfer, null, today, 500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, PaymentAccountType.MainCashTreasury, null,
            null, null, null, null, null, null, "Same cash transfer", null);
        Assert.False(validator.Validate(identicalCashTransfer).IsValid);

        var identicalBankTransfer = new CreateFinancialVoucherRequest(
            FinancialVoucherType.AccountTransfer, null, today, 500m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, 3, PaymentAccountType.BankAccount, 3,
            null, null, null, null, null, null, "Same bank transfer", null);
        Assert.False(validator.Validate(identicalBankTransfer).IsValid);

        var validTransfer = identicalBankTransfer with { DestinationBankAccountId = 4 };
        Assert.True(validator.Validate(validTransfer).IsValid);

        // ExpensePayment missing ExpenseCategory
        var invalidExpense = new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 150m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Rent", null);
        var resExp = validator.Validate(invalidExpense);
        Assert.False(resExp.IsValid);
        Assert.Contains(resExp.Errors, e => e.PropertyName == nameof(CreateFinancialVoucherRequest.ExpenseCategory));

        // Adjustment missing AdjustmentDirection
        var invalidAdj = new CreateFinancialVoucherRequest(
            FinancialVoucherType.Adjustment, null, today, 100m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Cash count diff", null);
        var resAdj = validator.Validate(invalidAdj);
        Assert.False(resAdj.IsValid);
        Assert.Contains(resAdj.Errors, e => e.PropertyName == nameof(CreateFinancialVoucherRequest.AdjustmentDirection));
    }

    [Fact]
    public void AccountStatementFilterValidator_RejectsInvertedDateRange()
    {
        var validator = new AccountStatementFilterRequestValidator();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var invalid = new AccountStatementFilterRequest { PartyId = 1, FromDate = today, ToDate = today.AddDays(-1) };
        Assert.False(validator.Validate(invalid).IsValid);

        var valid = new AccountStatementFilterRequest { PartyId = 1, FromDate = today.AddDays(-1), ToDate = today };
        Assert.True(validator.Validate(valid).IsValid);
    }
}
