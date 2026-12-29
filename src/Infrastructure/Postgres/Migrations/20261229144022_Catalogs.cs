using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class Catalogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "followups");

            migrationBuilder.CreateTable(
                name: "catalog_action",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    pricing = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: false),
                    procedure = table.Column<string>(type: "text", nullable: false),
                    own_work_order = table.Column<bool>(type: "boolean", nullable: false),
                    when_done = table.Column<string>(type: "text", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_action", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "catalog_version",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_version", x => x.id);
                    table.CheckConstraint("one_row", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "estimate_template",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estimate_template", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "event",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    handled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "issue_type",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_issue_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "catalog_action_line",
                schema: "followups",
                columns: table => new
                {
                    catalog_action_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    item = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(10,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_action_line", x => new { x.catalog_action_id, x.position });
                    table.ForeignKey(
                        name: "FK_catalog_action_line_catalog_action_catalog_action_id",
                        column: x => x.catalog_action_id,
                        principalSchema: "followups",
                        principalTable: "catalog_action",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "estimate_template_line",
                schema: "followups",
                columns: table => new
                {
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    item = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(10,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estimate_template_line", x => new { x.template_id, x.position });
                    table.ForeignKey(
                        name: "FK_estimate_template_line_estimate_template_template_id",
                        column: x => x.template_id,
                        principalSchema: "followups",
                        principalTable: "estimate_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subtype",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subtype", x => x.id);
                    table.ForeignKey(
                        name: "FK_subtype_issue_type_type_id",
                        column: x => x.type_id,
                        principalSchema: "followups",
                        principalTable: "issue_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "catalog_issue",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subtype_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    needs_action = table.Column<bool>(type: "boolean", nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_issue", x => x.id);
                    table.ForeignKey(
                        name: "FK_catalog_issue_subtype_subtype_id",
                        column: x => x.subtype_id,
                        principalSchema: "followups",
                        principalTable: "subtype",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match",
                schema: "followups",
                columns: table => new
                {
                    catalog_issue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    catalog_action_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rank = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_match", x => new { x.catalog_issue_id, x.catalog_action_id });
                    table.ForeignKey(
                        name: "FK_match_catalog_action_catalog_action_id",
                        column: x => x.catalog_action_id,
                        principalSchema: "followups",
                        principalTable: "catalog_action",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_match_catalog_issue_catalog_issue_id",
                        column: x => x.catalog_issue_id,
                        principalSchema: "followups",
                        principalTable: "catalog_issue",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "followups",
                table: "catalog_version",
                columns: new[] { "id", "version" },
                values: new object[] { 1, 0 });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_issue_subtype_id",
                schema: "followups",
                table: "catalog_issue",
                column: "subtype_id");

            migrationBuilder.CreateIndex(
                name: "event_to_handle",
                schema: "followups",
                table: "event",
                column: "id",
                filter: "handled_at is null");

            migrationBuilder.CreateIndex(
                name: "IX_match_catalog_action_id",
                schema: "followups",
                table: "match",
                column: "catalog_action_id");

            migrationBuilder.CreateIndex(
                name: "IX_subtype_type_id",
                schema: "followups",
                table: "subtype",
                column: "type_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "catalog_action_line",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "catalog_version",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "estimate_template_line",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "event",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "match",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "estimate_template",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "catalog_action",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "catalog_issue",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "subtype",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "issue_type",
                schema: "followups");
        }
    }
}
