using Microsoft.EntityFrameworkCore.Migrations;

namespace Creditor.Infrastructure.Persistence;

// Kept fixed for the PostgreSQL migration and the one-time upgrade of older local SQLite files.
public static class LoanSchema
{
    public static void AddTo(MigrationBuilder migrationBuilder)
    {
        var sqlite = migrationBuilder.ActiveProvider == "Microsoft.EntityFrameworkCore.Sqlite";
        migrationBuilder.CreateTable(
            name: "loans",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                BusinessId = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(maxLength: 120, nullable: false),
                Currency = table.Column<string>(maxLength: 3, nullable: false),
                PrincipalCents = table.Column<long>(nullable: false),
                AnnualRateBasisPoints = table.Column<int>(nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: sqlite ? "INTEGER" : null, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_loans", x => x.Id);
                table.UniqueConstraint("AK_loans_Id_BusinessId", x => new { x.Id, x.BusinessId });
                table.CheckConstraint("ck_loans_currency", "\"Currency\" IN ('PEN','USD')");
                table.CheckConstraint("ck_loans_principal", "\"PrincipalCents\" BETWEEN 1 AND 999999999");
                table.CheckConstraint("ck_loans_rate", "\"AnnualRateBasisPoints\" BETWEEN 0 AND 10000");
                table.ForeignKey(
                    name: "FK_loans_businesses_BusinessId",
                    column: x => x.BusinessId,
                    principalTable: "businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "loan_installments",
            columns: table => new
            {
                LoanId = table.Column<Guid>(nullable: false),
                Number = table.Column<int>(nullable: false),
                BusinessId = table.Column<Guid>(nullable: false),
                DueOn = table.Column<DateOnly>(nullable: false),
                AmountCents = table.Column<long>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_loan_installments", x => new { x.LoanId, x.Number });
                table.CheckConstraint("ck_loan_installments_amount", "\"AmountCents\" BETWEEN 1 AND 999999999");
                table.CheckConstraint("ck_loan_installments_number", "\"Number\" BETWEEN 1 AND 60");
                table.ForeignKey(
                    name: "FK_loan_installments_loans_LoanId_BusinessId",
                    columns: x => new { x.LoanId, x.BusinessId },
                    principalTable: "loans",
                    principalColumns: new[] { "Id", "BusinessId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_loan_installments_LoanId_BusinessId",
            table: "loan_installments",
            columns: new[] { "LoanId", "BusinessId" });

        migrationBuilder.CreateIndex(
            name: "IX_loans_BusinessId_CreatedAt",
            table: "loans",
            columns: new[] { "BusinessId", "CreatedAt" });
    }
}
