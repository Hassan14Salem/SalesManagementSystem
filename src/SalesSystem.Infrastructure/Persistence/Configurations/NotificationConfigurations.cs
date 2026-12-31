using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Notifications;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class AppNotificationConfiguration : IEntityTypeConfiguration<AppNotification>
{
    public void Configure(EntityTypeBuilder<AppNotification> builder)
    {
        builder.ToTable("AppNotifications");
        builder.HasKey(n => n.Id);

        builder.Property(n => n.TitleAr).HasMaxLength(250).IsRequired();
        builder.Property(n => n.TitleEn).HasMaxLength(250).IsRequired();
        builder.Property(n => n.DescriptionAr).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.DescriptionEn).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.RequiredPermission).HasMaxLength(100);
        builder.Property(n => n.EntityType).HasMaxLength(50);
        builder.Property(n => n.EntityId).HasMaxLength(100);
        builder.Property(n => n.ReferenceNumber).HasMaxLength(100);
        builder.Property(n => n.DeduplicationKey).HasMaxLength(200).IsRequired();
        builder.Property(n => n.CreatedBy).HasMaxLength(100);
        builder.Property(n => n.UpdatedBy).HasMaxLength(100);
        builder.Property(n => n.RowVersion).IsRowVersion();

        builder.HasIndex(n => n.DeduplicationKey);
        builder.HasIndex(n => new { n.Category, n.Type, n.TimestampUtc });
        builder.HasIndex(n => new { n.WarehouseId, n.TimestampUtc });
        builder.HasIndex(n => n.TargetUserId);

        builder.HasOne(n => n.Warehouse)
            .WithMany()
            .HasForeignKey(n => n.WarehouseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(n => n.TargetUser)
            .WithMany()
            .HasForeignKey(n => n.TargetUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(n => n.ReadStates)
            .WithOne(r => r.Notification)
            .HasForeignKey(r => r.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationUserReadConfiguration : IEntityTypeConfiguration<NotificationUserRead>
{
    public void Configure(EntityTypeBuilder<NotificationUserRead> builder)
    {
        builder.ToTable("NotificationUserReads");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.HasIndex(r => new { r.NotificationId, r.UserId }).IsUnique();
        builder.HasIndex(r => new { r.UserId, r.IsRead });

        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
