using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Creditor.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrivateReceiptsAndVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_payments_Id_PurchaseId_BusinessId",
                table: "payments",
                columns: new[] { "Id", "PurchaseId", "BusinessId" });

            migrationBuilder.CreateTable(
                name: "attachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    FileName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    StoredName = table.Column<string>(type: "character varying(37)", maxLength: 37, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.Id);
                    table.CheckConstraint("ck_attachments_length", "\"Length\" > 0 AND \"Length\" <= 2097152");
                    table.CheckConstraint("ck_attachments_type", "\"ContentType\" IN ('application/pdf', 'image/png', 'image/jpeg')");
                    table.ForeignKey(
                        name: "FK_attachments_payments_PaymentId_PurchaseId_BusinessId",
                        columns: x => new { x.PaymentId, x.PurchaseId, x.BusinessId },
                        principalTable: "payments",
                        principalColumns: new[] { "Id", "PurchaseId", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_attachments_purchases_PurchaseId_BusinessId",
                        columns: x => new { x.PurchaseId, x.BusinessId },
                        principalTable: "purchases",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_PaymentId_PurchaseId_BusinessId",
                table: "attachments",
                columns: new[] { "PaymentId", "PurchaseId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_PurchaseId_BusinessId",
                table: "attachments",
                columns: new[] { "PurchaseId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_StoredName",
                table: "attachments",
                column: "StoredName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_attachments_payment_voucher",
                table: "attachments",
                column: "PaymentId",
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_attachments_purchase_receipt",
                table: "attachments",
                columns: new[] { "BusinessId", "PurchaseId" },
                unique: true,
                filter: "\"PaymentId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attachments");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_payments_Id_PurchaseId_BusinessId",
                table: "payments");
        }
    }
}
