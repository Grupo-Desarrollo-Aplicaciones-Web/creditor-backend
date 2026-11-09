using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Creditor.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTreasuryLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "treasury_parties",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_parties", x => x.Id);
                    table.UniqueConstraint("AK_treasury_parties_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.CheckConstraint("ck_treasury_party_type", "\"Type\" IN ('person', 'company')");
                    table.ForeignKey(
                        name: "FK_treasury_parties_businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treasury_accounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    HolderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Ending = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_accounts", x => x.Id);
                    table.UniqueConstraint("AK_treasury_accounts_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.CheckConstraint("ck_treasury_account_currency", "\"Currency\" IN ('PEN', 'USD')");
                    table.CheckConstraint("ck_treasury_account_kind", "\"Kind\" IN ('bank', 'cash')");
                    table.ForeignKey(
                        name: "FK_treasury_accounts_treasury_parties_HolderId_BusinessId",
                        columns: x => new { x.HolderId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treasury_projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BudgetCents = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_projects", x => x.Id);
                    table.UniqueConstraint("AK_treasury_projects_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.CheckConstraint("ck_treasury_project_budget", "\"BudgetCents\" IS NULL OR (\"BudgetCents\" > 0 AND \"BudgetCents\" <= 999999999)");
                    table.CheckConstraint("ck_treasury_project_currency", "\"Currency\" IN ('PEN', 'USD')");
                    table.ForeignKey(
                        name: "FK_treasury_projects_treasury_parties_OwnerId_BusinessId",
                        columns: x => new { x.OwnerId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_projects_treasury_parties_ResponsibleId_BusinessId",
                        columns: x => new { x.ResponsibleId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treasury_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignedCents = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BookedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NormalizedReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CounterpartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_movements", x => x.Id);
                    table.UniqueConstraint("AK_treasury_movements_Id_BusinessId_AccountId", x => new { x.Id, x.BusinessId, x.AccountId });
                    table.CheckConstraint("ck_treasury_movement_amount", "\"SignedCents\" <> 0 AND \"SignedCents\" BETWEEN -999999999 AND 999999999");
                    table.CheckConstraint("ck_treasury_movement_date", "\"BookedOn\" BETWEEN '2000-01-01' AND '2100-12-31'");
                    table.CheckConstraint("ck_treasury_movement_kind", "\"Kind\" IN ('income','expense','thirdParty','reimbursement','loan','opening','unclassified','collection')");
                    table.ForeignKey(
                        name: "FK_treasury_movements_treasury_accounts_AccountId_BusinessId",
                        columns: x => new { x.AccountId, x.BusinessId },
                        principalTable: "treasury_accounts",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_movements_treasury_parties_CounterpartyId_Business~",
                        columns: x => new { x.CounterpartyId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treasury_allocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    MovementId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Cents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_allocations", x => x.Id);
                    table.CheckConstraint("ck_treasury_allocation_amount", "\"Cents\" > 0 AND \"Cents\" <= 999999999");
                    table.ForeignKey(
                        name: "FK_treasury_allocations_treasury_movements_MovementId_Business~",
                        columns: x => new { x.MovementId, x.BusinessId, x.AccountId },
                        principalTable: "treasury_movements",
                        principalColumns: new[] { "Id", "BusinessId", "AccountId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_allocations_treasury_parties_OwnerId_BusinessId",
                        columns: x => new { x.OwnerId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_allocations_treasury_parties_ResponsibleId_Busines~",
                        columns: x => new { x.ResponsibleId, x.BusinessId },
                        principalTable: "treasury_parties",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_allocations_treasury_projects_ProjectId_BusinessId",
                        columns: x => new { x.ProjectId, x.BusinessId },
                        principalTable: "treasury_projects",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treasury_operations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    MovementId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_operations", x => x.Id);
                    table.CheckConstraint("ck_treasury_operation_kind", "\"Kind\" IN ('movement','allocate')");
                    table.ForeignKey(
                        name: "FK_treasury_operations_treasury_accounts_AccountId_BusinessId",
                        columns: x => new { x.AccountId, x.BusinessId },
                        principalTable: "treasury_accounts",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_treasury_operations_treasury_movements_MovementId_BusinessI~",
                        columns: x => new { x.MovementId, x.BusinessId, x.AccountId },
                        principalTable: "treasury_movements",
                        principalColumns: new[] { "Id", "BusinessId", "AccountId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_accounts_BusinessId_Name",
                table: "treasury_accounts",
                columns: new[] { "BusinessId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_accounts_HolderId_BusinessId",
                table: "treasury_accounts",
                columns: new[] { "HolderId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_BusinessId_OwnerId_AccountId",
                table: "treasury_allocations",
                columns: new[] { "BusinessId", "OwnerId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_BusinessId_ProjectId",
                table: "treasury_allocations",
                columns: new[] { "BusinessId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_MovementId_BusinessId_AccountId",
                table: "treasury_allocations",
                columns: new[] { "MovementId", "BusinessId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_OwnerId_BusinessId",
                table: "treasury_allocations",
                columns: new[] { "OwnerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_ProjectId_BusinessId",
                table: "treasury_allocations",
                columns: new[] { "ProjectId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_ResponsibleId_BusinessId",
                table: "treasury_allocations",
                columns: new[] { "ResponsibleId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_movements_AccountId_BusinessId",
                table: "treasury_movements",
                columns: new[] { "AccountId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_movements_BusinessId_AccountId_BookedOn",
                table: "treasury_movements",
                columns: new[] { "BusinessId", "AccountId", "BookedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_movements_CounterpartyId_BusinessId",
                table: "treasury_movements",
                columns: new[] { "CounterpartyId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "ux_treasury_movement_reference",
                table: "treasury_movements",
                columns: new[] { "AccountId", "NormalizedReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_treasury_operations_AccountId_BusinessId",
                table: "treasury_operations",
                columns: new[] { "AccountId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_operations_MovementId_BusinessId_AccountId",
                table: "treasury_operations",
                columns: new[] { "MovementId", "BusinessId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "ux_treasury_operation_request",
                table: "treasury_operations",
                columns: new[] { "BusinessId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_treasury_parties_BusinessId_Name",
                table: "treasury_parties",
                columns: new[] { "BusinessId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_projects_BusinessId_Name",
                table: "treasury_projects",
                columns: new[] { "BusinessId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_projects_OwnerId_BusinessId",
                table: "treasury_projects",
                columns: new[] { "OwnerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_projects_ResponsibleId_BusinessId",
                table: "treasury_projects",
                columns: new[] { "ResponsibleId", "BusinessId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "treasury_allocations");

            migrationBuilder.DropTable(
                name: "treasury_operations");

            migrationBuilder.DropTable(
                name: "treasury_projects");

            migrationBuilder.DropTable(
                name: "treasury_movements");

            migrationBuilder.DropTable(
                name: "treasury_accounts");

            migrationBuilder.DropTable(
                name: "treasury_parties");
        }
    }
}
