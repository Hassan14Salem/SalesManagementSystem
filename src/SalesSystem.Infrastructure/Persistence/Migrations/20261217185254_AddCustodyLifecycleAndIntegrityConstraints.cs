using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustodyLifecycleAndIntegrityConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VehicleWeeklyCustodies_VehicleId_WeekStartDate",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.AddColumn<int>(
                name: "CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsumedByCustodyId",
                table: "VehicleWeeklyCustodies",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VehicleWeeklyCustodies_VehicleId_WeekStartDate",
                table: "VehicleWeeklyCustodies",
                columns: new[] { "VehicleId", "WeekStartDate" });

            migrationBuilder.CreateIndex(
                name: "UX_VehicleWeeklyCustodies_ActivePerson",
                table: "VehicleWeeklyCustodies",
                columns: new[] { "ResponsiblePersonType", "ResponsiblePersonId" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_VehicleWeeklyCustodies_ActiveVehicle",
                table: "VehicleWeeklyCustodies",
                column: "VehicleId",
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_VehicleWeeklyCustodies_CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies",
                column: "CarriedForwardFromCustodyId",
                unique: true,
                filter: "[CarriedForwardFromCustodyId] IS NOT NULL AND [Status] <> 3");

            migrationBuilder.AddForeignKey(
                name: "FK_VehicleWeeklyCustodies_VehicleWeeklyCustodies_CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies",
                column: "CarriedForwardFromCustodyId",
                principalTable: "VehicleWeeklyCustodies",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VehicleWeeklyCustodies_VehicleWeeklyCustodies_CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "IX_VehicleWeeklyCustodies_VehicleId_WeekStartDate",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "UX_VehicleWeeklyCustodies_ActivePerson",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "UX_VehicleWeeklyCustodies_ActiveVehicle",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropIndex(
                name: "UX_VehicleWeeklyCustodies_CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropColumn(
                name: "CarriedForwardFromCustodyId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.DropColumn(
                name: "ConsumedByCustodyId",
                table: "VehicleWeeklyCustodies");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleWeeklyCustodies_VehicleId_WeekStartDate",
                table: "VehicleWeeklyCustodies",
                columns: new[] { "VehicleId", "WeekStartDate" },
                unique: true,
                filter: "[Status] <> 3");
        }
    }
}
