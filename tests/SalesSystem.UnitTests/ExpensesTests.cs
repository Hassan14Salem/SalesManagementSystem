using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Expenses;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class ExpensesTests
{
    [Fact]
    public void Expense_DomainTransitions_EnforceDraftApprovalAndCancellationReason()
    {
        var expense = new Expense
        {
            ExpenseNumber = "EXP-TEST-01",
            Amount = 350m,
            Beneficiary = "Power Utility Co"
        };

        expense.EnsureDraft();
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Not approved"));

        expense.MarkApproved(DateTimeOffset.UtcNow, "admin");
        Assert.Equal(DocumentStatus.Approved, expense.Status);
        Assert.Throws<DomainException>(() => expense.EnsureDraft());
        Assert.Throws<DomainException>(() => expense.MarkApproved(DateTimeOffset.UtcNow, "admin"));
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "   "));

        expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Duplicate entry");
        Assert.Equal(DocumentStatus.Cancelled, expense.Status);
        Assert.Equal("Duplicate entry", expense.CancellationReason);
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Double cancel"));
    }

    [Fact]
    public void ExpenseValidators_EnforceRequiredFieldsAndDateBounds()
    {
        var createValidator = new CreateExpenseRequestValidator();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var invalid = new CreateExpenseRequest(
            ExpenseCategoryId: 0,
            ExpenseNumber: null,
            ExpenseDate: today,
            Amount: 0m,
            PaymentMethod: PaymentMethod.BankTransfer,
            AccountType: PaymentAccountType.BankAccount,
            BankAccountId: null,
            Beneficiary: " ",
            ReferenceNumber: null,
            Notes: null);

        var res = createValidator.Validate(invalid);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.ExpenseCategoryId));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Amount));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.BankAccountId));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Beneficiary));

        var valid = invalid with
        {
            ExpenseCategoryId = 1,
            Amount = 250m,
            BankAccountId = 2,
            Beneficiary = "Landlord Co"
        };
        Assert.True(createValidator.Validate(valid).IsValid);

        var reportValidator = new ExpenseReportFilterRequestValidator();
        Assert.False(reportValidator.Validate(new ExpenseReportFilterRequest { FromDate = today, ToDate = today.AddDays(-1) }).IsValid);
        Assert.True(reportValidator.Validate(new ExpenseReportFilterRequest { FromDate = today.AddDays(-1), ToDate = today }).IsValid);
    }
}
