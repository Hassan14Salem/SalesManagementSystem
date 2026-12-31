using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVehicleExpenseAssignmentChainAndBusinessTimezone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "InitialAssignmentId",
                table: "VehicleWeeklyCustodies",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VehicleAssignmentId",
                table: "VehicleExpenses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BusinessTimeZoneId",
                table: "SystemSettings",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Africa/Cairo");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleWeeklyCustodies_InitialAssignmentId",
                table: "VehicleWeeklyCustodies",
                column: "InitialAssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleExpenses_VehicleAssignmentId",
                table: "VehicleExpenses",
                column: "VehicleAssignmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_VehicleExpenses_VehicleAssignments_VehicleAssignmentId",
                table: "VehicleExpenses",
                column: "VehicleAssignmentId",
                principalTable: "VehicleAssignments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_VehicleWeeklyCustodies_VehicleAssignments_InitialAssignmentId",
                table: "VehicleWeeklyCustodies",
                column: "InitialAssignmentId",
                principalTable: "VehicleAssignments",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VehicleExpenses_VehicleAssignments_VehicleAssignmentId",
                table: "VehicleExpenses");

            migrationBuilder.DropForeignKey(
                name: "FK_VehicleWeeklyCustodies_VehicleAssignments_InitialAssignmentId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "IX_VehicleWeeklyCustodies_InitialAssignmentId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "IX_VehicleExpenses_VehicleAssignmentId",
                table: "VehicleExpenses");

            migrationBuilder.DropColumn(
                name: "InitialAssignmentId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropColumn(
                name: "VehicleAssignmentId",
                table: "VehicleExpenses");

            migrationBuilder.DropColumn(
                name: "BusinessTimeZoneId",
                table: "SystemSettings");
        }
    }
}
