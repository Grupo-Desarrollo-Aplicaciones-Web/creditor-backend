using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Creditor.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceReportedFinancialBounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchases_amount",
                table: "purchases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_amount",
                table: "payments");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchases_amount",
                table: "purchases",
                sql: "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 9999999.99");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchases_date_bounds",
                table: "purchases",
                sql: "\"PurchasedOn\" >= '2000-01-01' AND \"DueOn\" <= '2100-12-31'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_amount",
                table: "payments",
                sql: "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 9999999.99");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchases_amount",
                table: "purchases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchases_date_bounds",
                table: "purchases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_amount",
                table: "payments");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchases_amount",
                table: "purchases",
                sql: "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 999999999999.99");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_amount",
                table: "payments",
                sql: "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 999999999999.99");
        }
    }
}
