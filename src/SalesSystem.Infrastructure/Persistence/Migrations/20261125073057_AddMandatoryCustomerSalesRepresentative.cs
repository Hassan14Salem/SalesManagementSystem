using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMandatoryCustomerSalesRepresentative : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SalesRepresentativeId",
                table: "Customers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerSalesRepresentativeAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    SalesRepresentativeId = table.Column<int>(type: "int", nullable: false),
                    AssignedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AssignedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EndedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EndedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSalesRepresentativeAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerSalesRepresentativeAssignments_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerSalesRepresentativeAssignments_SalesRepresentatives_SalesRepresentativeId",
                        column: x => x.SalesRepresentativeId,
                        principalTable: "SalesRepresentatives",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_SalesRepresentativeId",
                table: "Customers",
                column: "SalesRepresentativeId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSalesRepresentativeAssignments_CustomerId_IsCurrent",
                table: "CustomerSalesRepresentativeAssignments",
                columns: new[] { "CustomerId", "IsCurrent" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSalesRepresentativeAssignments_SalesRepresentativeId",
                table: "CustomerSalesRepresentativeAssignments",
                column: "SalesRepresentativeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_SalesRepresentatives_SalesRepresentativeId",
                table: "Customers",
                column: "SalesRepresentativeId",
                principalTable: "SalesRepresentatives",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(@"
                UPDATE c
                SET c.SalesRepresentativeId = ISNULL(
                    (SELECT TOP 1 i.SalesRepresentativeId FROM SalesInvoices i WHERE i.CustomerId = c.Id AND i.SalesRepresentativeId IS NOT NULL ORDER BY i.Id DESC),
                    (SELECT TOP 1 r.Id FROM SalesRepresentatives r WHERE r.IsActive = 1 ORDER BY r.Id)
                )
                FROM Customers c
                WHERE c.SalesRepresentativeId IS NULL;

                INSERT INTO CustomerSalesRepresentativeAssignments (CustomerId, SalesRepresentativeId, AssignedAtUtc, AssignedBy, IsCurrent, Notes)
                SELECT c.Id, c.SalesRepresentativeId, c.CreatedAtUtc, ISNULL(c.CreatedBy, 'System'), 1, 'Initial legacy assignment'
                FROM Customers c
                WHERE c.SalesRepresentativeId IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM CustomerSalesRepresentativeAssignments a WHERE a.CustomerId = c.Id);
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_SalesRepresentatives_SalesRepresentativeId",
                table: "Customers");

            migrationBuilder.DropTable(
                name: "CustomerSalesRepresentativeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_Customers_SalesRepresentativeId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "SalesRepresentativeId",
                table: "Customers");
        }
    }
}
