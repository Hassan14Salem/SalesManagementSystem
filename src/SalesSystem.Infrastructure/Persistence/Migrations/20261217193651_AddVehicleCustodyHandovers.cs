using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVehicleCustodyHandovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VehicleCustodyHandovers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustodyId = table.Column<int>(type: "int", nullable: false),
                    VehicleId = table.Column<int>(type: "int", nullable: false),
                    PreviousResponsiblePersonType = table.Column<int>(type: "int", nullable: false),
                    PreviousResponsiblePersonId = table.Column<int>(type: "int", nullable: false),
                    NewResponsiblePersonType = table.Column<int>(type: "int", nullable: false),
                    NewResponsiblePersonId = table.Column<int>(type: "int", nullable: false),
                    HandoverDate = table.Column<DateOnly>(type: "date", nullable: false),
                    HandedOverAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    HandedOverBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    PreviousAssignmentId = table.Column<int>(type: "int", nullable: true),
                    NewAssignmentId = table.Column<int>(type: "int", nullable: false),
                    BalanceAtHandover = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleCustodyHandovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VehicleCustodyHandovers_VehicleWeeklyCustodies_CustodyId",
                        column: x => x.CustodyId,
                        principalTable: "VehicleWeeklyCustodies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleCustodyHandovers_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleCustodyHandovers_CustodyId_HandedOverAtUtc",
                table: "VehicleCustodyHandovers",
                columns: new[] { "CustodyId", "HandedOverAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleCustodyHandovers_VehicleId_HandedOverAtUtc",
                table: "VehicleCustodyHandovers",
                columns: new[] { "VehicleId", "HandedOverAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VehicleCustodyHandovers");
        }
    }
}
