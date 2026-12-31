using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesRepresentativeTargetCurrentUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SalesRepresentativeTargets_SalesRepresentativeId_FinancialYear_IsCurrent",
                table: "SalesRepresentativeTargets");

            migrationBuilder.CreateIndex(
                name: "UX_SalesRepresentativeTargets_Rep_Year_IsCurrent",
                table: "SalesRepresentativeTargets",
                columns: new[] { "SalesRepresentativeId", "FinancialYear" },
                unique: true,
                filter: "[IsCurrent] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_SalesRepresentativeTargets_Rep_Year_IsCurrent",
                table: "SalesRepresentativeTargets");

            migrationBuilder.CreateIndex(
                name: "IX_SalesRepresentativeTargets_SalesRepresentativeId_FinancialYear_IsCurrent",
                table: "SalesRepresentativeTargets",
                columns: new[] { "SalesRepresentativeId", "FinancialYear", "IsCurrent" });
        }
    }
}
