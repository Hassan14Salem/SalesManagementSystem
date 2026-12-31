using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialVoucherBeneficiaryColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EmployeeId",
                table: "FinancialVouchers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SalesRepresentativeId",
                table: "FinancialVouchers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialVouchers_EmployeeId_VoucherType_ExpenseCategory_Status",
                table: "FinancialVouchers",
                columns: new[] { "EmployeeId", "VoucherType", "ExpenseCategory", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialVouchers_SalesRepresentativeId_VoucherType_ExpenseCategory_Status",
                table: "FinancialVouchers",
                columns: new[] { "SalesRepresentativeId", "VoucherType", "ExpenseCategory", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialVouchers_Employees_EmployeeId",
                table: "FinancialVouchers",
                column: "EmployeeId",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialVouchers_SalesRepresentatives_SalesRepresentativeId",
                table: "FinancialVouchers",
                column: "SalesRepresentativeId",
                principalTable: "SalesRepresentatives",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialVouchers_Employees_EmployeeId",
                table: "FinancialVouchers");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialVouchers_SalesRepresentatives_SalesRepresentativeId",
                table: "FinancialVouchers");

            migrationBuilder.DropIndex(
                name: "IX_FinancialVouchers_EmployeeId_VoucherType_ExpenseCategory_Status",
                table: "FinancialVouchers");

            migrationBuilder.DropIndex(
                name: "IX_FinancialVouchers_SalesRepresentativeId_VoucherType_ExpenseCategory_Status",
                table: "FinancialVouchers");

            migrationBuilder.DropColumn(
                name: "EmployeeId",
                table: "FinancialVouchers");

            migrationBuilder.DropColumn(
                name: "SalesRepresentativeId",
                table: "FinancialVouchers");
        }
    }
}
