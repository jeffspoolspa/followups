using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class DetailsTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "details_template_id",
                schema: "followups",
                table: "catalog_issue",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "details_template",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    sections = table.Column<string>(type: "jsonb", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_details_template", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_issue_details_template_id",
                schema: "followups",
                table: "catalog_issue",
                column: "details_template_id");

            migrationBuilder.AddForeignKey(
                name: "FK_catalog_issue_details_template_details_template_id",
                schema: "followups",
                table: "catalog_issue",
                column: "details_template_id",
                principalSchema: "followups",
                principalTable: "details_template",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_catalog_issue_details_template_details_template_id",
                schema: "followups",
                table: "catalog_issue");

            migrationBuilder.DropTable(
                name: "details_template",
                schema: "followups");

            migrationBuilder.DropIndex(
                name: "IX_catalog_issue_details_template_id",
                schema: "followups",
                table: "catalog_issue");

            migrationBuilder.DropColumn(
                name: "details_template_id",
                schema: "followups",
                table: "catalog_issue");
        }
    }
}
