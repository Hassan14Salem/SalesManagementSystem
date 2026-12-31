using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationsModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BackupReminderDays",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CustomerPaymentDueSoonDays",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "EnableBackupNotifications",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableCustomerFinancialNotifications",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableInventoryNotifications",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableSupplierFinancialNotifications",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastBackupAtUtc",
                table: "SystemSettings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyBackupReminder",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyCustomerCreditLimitWarning",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyCustomerPaymentDueSoon",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyCustomerPaymentOverdue",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyProductExpired",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyProductNearExpiration",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyStockBelowMinimum",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyStockZero",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifySupplierPayableReminder",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifySupplierPaymentDue",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SupplierPaymentDueSoonDays",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AppNotifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Category = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Severity = table.Column<int>(type: "int", nullable: false),
                    TitleAr = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    TitleEn = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    DescriptionAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DescriptionEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    TimestampUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: true),
                    RequiredPermission = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TargetUserId = table.Column<int>(type: "int", nullable: true),
                    EntityType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    EntityId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DeduplicationKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsDismissed = table.Column<bool>(type: "bit", nullable: false),
                    DismissedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppNotifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppNotifications_Users_TargetUserId",
                        column: x => x.TargetUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AppNotifications_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "NotificationUserReads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NotificationId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    ReadAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationUserReads", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationUserReads_AppNotifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "AppNotifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NotificationUserReads_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_Category_Type_TimestampUtc",
                table: "AppNotifications",
                columns: new[] { "Category", "Type", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_DeduplicationKey",
                table: "AppNotifications",
                column: "DeduplicationKey");

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_TargetUserId",
                table: "AppNotifications",
                column: "TargetUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_WarehouseId_TimestampUtc",
                table: "AppNotifications",
                columns: new[] { "WarehouseId", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationUserReads_NotificationId_UserId",
                table: "NotificationUserReads",
                columns: new[] { "NotificationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationUserReads_UserId_IsRead",
                table: "NotificationUserReads",
                columns: new[] { "UserId", "IsRead" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationUserReads");

            migrationBuilder.DropTable(
                name: "AppNotifications");

            migrationBuilder.DropColumn(
                name: "BackupReminderDays",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "CustomerPaymentDueSoonDays",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "EnableBackupNotifications",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "EnableCustomerFinancialNotifications",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "EnableInventoryNotifications",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "EnableSupplierFinancialNotifications",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "LastBackupAtUtc",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyBackupReminder",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyCustomerCreditLimitWarning",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyCustomerPaymentDueSoon",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyCustomerPaymentOverdue",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyProductExpired",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyProductNearExpiration",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyStockBelowMinimum",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifyStockZero",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifySupplierPayableReminder",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "NotifySupplierPaymentDue",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "SupplierPaymentDueSoonDays",
                table: "SystemSettings");
        }
    }
}
