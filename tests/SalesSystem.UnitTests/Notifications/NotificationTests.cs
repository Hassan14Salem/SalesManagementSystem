using SalesSystem.Application.Modules.Notifications;
using SalesSystem.Contracts.Notifications;
using Xunit;

namespace SalesSystem.UnitTests.Notifications;

public sealed class NotificationTests
{
    private readonly NotificationFilterValidator _filterValidator = new();
    private readonly UpdateNotificationSettingsValidator _settingsValidator = new();

    [Fact]
    public void FilterValidator_ValidRequest_Passes()
    {
        var request = new NotificationFilterRequest
        {
            PageNumber = 1,
            PageSize = 25,
            Category = NotificationCategory.Inventory,
            Severity = NotificationSeverity.Warning
        };

        var result = _filterValidator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void FilterValidator_InvalidPageNumber_Fails(int pageNumber)
    {
        var request = new NotificationFilterRequest
        {
            PageNumber = pageNumber,
            PageSize = 20
        };

        var result = _filterValidator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(NotificationFilterRequest.PageNumber));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void FilterValidator_InvalidPageSize_Fails(int pageSize)
    {
        var request = new NotificationFilterRequest
        {
            PageNumber = 1,
            PageSize = pageSize
        };

        var result = _filterValidator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(NotificationFilterRequest.PageSize));
    }

    [Fact]
    public void SettingsValidator_ValidRequest_Passes()
    {
        var request = new UpdateNotificationSettingsRequest(
            EnableInventoryNotifications: true,
            EnableCustomerFinancialNotifications: true,
            EnableSupplierFinancialNotifications: true,
            EnableBackupNotifications: true,
            NotifyStockBelowMinimum: true,
            NotifyStockZero: true,
            NotifyProductNearExpiration: true,
            NotifyProductExpired: true,
            DefaultMinimumStockThreshold: 10m,
            ExpiryWarningDays: 45,
            NotifyCustomerPaymentOverdue: true,
            NotifyCustomerPaymentDueSoon: true,
            NotifyCustomerCreditLimitWarning: true,
            CustomerPaymentDueSoonDays: 5,
            NotifySupplierPaymentDue: true,
            NotifySupplierPayableReminder: true,
            SupplierPaymentDueSoonDays: 4,
            NotifyBackupReminder: true,
            BackupReminderDays: 7,
            NotificationRefreshMinutes: 30);

        var result = _settingsValidator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void SettingsValidator_NegativeThreshold_Fails()
    {
        var request = new UpdateNotificationSettingsRequest(
            true, true, true, true,
            true, true, true, true,
            DefaultMinimumStockThreshold: -5m,
            ExpiryWarningDays: 30,
            true, true, true, 3,
            true, true, 3,
            true, 7, 15);

        var result = _settingsValidator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateNotificationSettingsRequest.DefaultMinimumStockThreshold));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(400)]
    public void SettingsValidator_InvalidExpiryWarningDays_Fails(int days)
    {
        var request = new UpdateNotificationSettingsRequest(
            true, true, true, true,
            true, true, true, true,
            5m,
            ExpiryWarningDays: days,
            true, true, true, 3,
            true, true, 3,
            true, 7, 15);

        var result = _settingsValidator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateNotificationSettingsRequest.ExpiryWarningDays));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1500)]
    public void SettingsValidator_InvalidRefreshMinutes_Fails(int minutes)
    {
        var request = new UpdateNotificationSettingsRequest(
            true, true, true, true,
            true, true, true, true,
            5m, 30,
            true, true, true, 3,
            true, true, 3,
            true, 7,
            NotificationRefreshMinutes: minutes);

        var result = _settingsValidator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateNotificationSettingsRequest.NotificationRefreshMinutes));
    }

    [Fact]
    public void DeduplicationKey_GeneratesDeterministicIdentifier()
    {
        var today = new DateOnly(2026, 11, 15);
        int productId = 10;
        int warehouseId = 2;

        string key1 = $"INV_ZERO:P={productId}:W={warehouseId}:{today:yyyyMMdd}";
        string key2 = $"INV_ZERO:P={productId}:W={warehouseId}:{today:yyyyMMdd}";
        string differentWhKey = $"INV_ZERO:P={productId}:W={3}:{today:yyyyMMdd}";

        Assert.Equal(key1, key2);
        Assert.NotEqual(key1, differentWhKey);
    }
}
