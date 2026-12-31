using FluentValidation;
using SalesSystem.Contracts.Notifications;

namespace SalesSystem.Application.Modules.Notifications;

public sealed class NotificationFilterValidator : AbstractValidator<NotificationFilterRequest>
{
    public NotificationFilterValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithMessage("PageNumber must be greater than or equal to 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("PageSize must be between 1 and 100.");
    }
}

public sealed class UpdateNotificationSettingsValidator : AbstractValidator<UpdateNotificationSettingsRequest>
{
    public UpdateNotificationSettingsValidator()
    {
        RuleFor(x => x.DefaultMinimumStockThreshold)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Default minimum stock threshold cannot be negative.")
            .Must(t => t == decimal.Truncate(t))
            .WithMessage("Default minimum stock threshold must be a whole number (integer).");

        RuleFor(x => x.ExpiryWarningDays)
            .InclusiveBetween(1, 365)
            .WithMessage("Expiry warning days must be between 1 and 365.");

        RuleFor(x => x.CustomerPaymentDueSoonDays)
            .InclusiveBetween(1, 90)
            .WithMessage("Customer payment due soon warning days must be between 1 and 90.");

        RuleFor(x => x.SupplierPaymentDueSoonDays)
            .InclusiveBetween(1, 90)
            .WithMessage("Supplier payment due soon warning days must be between 1 and 90.");

        RuleFor(x => x.BackupReminderDays)
            .InclusiveBetween(1, 90)
            .WithMessage("Backup reminder days must be between 1 and 90.");

        RuleFor(x => x.NotificationRefreshMinutes)
            .InclusiveBetween(1, 1440)
            .WithMessage("Notification refresh interval must be between 1 and 1440 minutes.");
    }
}
