using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServiceOrders_PurchaseRequestId",
                table: "ServiceOrders");

            migrationBuilder.DropIndex(
                name: "IX_quotations_PurchaseRequestId",
                table: "quotations");

            migrationBuilder.DropIndex(
                name: "IX_QuotationAttachments_QuotationId",
                table: "QuotationAttachments");

            migrationBuilder.AddColumn<bool>(
                name: "IsInactive",
                table: "works",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHidden",
                table: "quotations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "QuotationAttachments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "QuotationAttachments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "QuotationAttachments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHidden",
                table: "PurchaseOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "WorkflowReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowReturns", x => x.Id);
                });

            // Before this migration, work deactivation reused IsDeleted.
            migrationBuilder.Sql("""
                UPDATE works
                SET "IsInactive" = TRUE, "IsDeleted" = FALSE, "DeletedAt" = NULL
                WHERE "IsDeleted" = TRUE AND "DeletedBy" IS NULL;
                """);

            // Keep every legacy file and select the most recent as the current version.
            migrationBuilder.Sql("""
                WITH versions AS (
                    SELECT "Id",
                        ROW_NUMBER() OVER (
                            PARTITION BY "QuotationId", "SupplierId"
                            ORDER BY "UploadedAt" DESC, "Id" DESC
                        ) AS position
                    FROM "QuotationAttachments"
                )
                UPDATE "QuotationAttachments" AS attachment
                SET "IsCurrent" = (versions.position = 1)
                FROM versions
                WHERE versions."Id" = attachment."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOrders_PurchaseRequestId",
                table: "ServiceOrders",
                column: "PurchaseRequestId",
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_quotations_CreatedBy",
                table: "quotations",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_quotations_PurchaseRequestId",
                table: "quotations",
                column: "PurchaseRequestId",
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_QuotationAttachments_QuotationId_SupplierId",
                table: "QuotationAttachments",
                columns: new[] { "QuotationId", "SupplierId" },
                unique: true,
                filter: "\"IsCurrent\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowReturns_RecipientId_CreatedAt",
                table: "WorkflowReturns",
                columns: new[] { "RecipientId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_quotations_users_CreatedBy",
                table: "quotations",
                column: "CreatedBy",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_quotations_users_CreatedBy",
                table: "quotations");

            migrationBuilder.DropTable(
                name: "WorkflowReturns");

            migrationBuilder.DropIndex(
                name: "IX_ServiceOrders_PurchaseRequestId",
                table: "ServiceOrders");

            migrationBuilder.DropIndex(
                name: "IX_quotations_CreatedBy",
                table: "quotations");

            migrationBuilder.DropIndex(
                name: "IX_quotations_PurchaseRequestId",
                table: "quotations");

            migrationBuilder.DropIndex(
                name: "IX_QuotationAttachments_QuotationId_SupplierId",
                table: "QuotationAttachments");

            migrationBuilder.DropColumn(
                name: "IsInactive",
                table: "works");

            migrationBuilder.DropColumn(
                name: "IsHidden",
                table: "quotations");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "QuotationAttachments");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "QuotationAttachments");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "QuotationAttachments");

            migrationBuilder.DropColumn(
                name: "IsHidden",
                table: "PurchaseOrders");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOrders_PurchaseRequestId",
                table: "ServiceOrders",
                column: "PurchaseRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_quotations_PurchaseRequestId",
                table: "quotations",
                column: "PurchaseRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_QuotationAttachments_QuotationId",
                table: "QuotationAttachments",
                column: "QuotationId");
        }
    }
}
