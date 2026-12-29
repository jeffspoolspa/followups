using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class FollowUps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "estimate",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    edited = table.Column<bool>(type: "boolean", nullable: false),
                    outcome = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estimate", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "follow_up",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<string>(type: "text", nullable: false),
                    customer_name = table.Column<string>(type: "text", nullable: false),
                    visit_id = table.Column<string>(type: "text", nullable: true),
                    visit_date = table.Column<DateOnly>(type: "date", nullable: true),
                    technician = table.Column<string>(type: "text", nullable: true),
                    equipment_off = table.Column<bool>(type: "boolean", nullable: false),
                    split_from = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_follow_up", x => x.id);
                    table.ForeignKey(
                        name: "FK_follow_up_follow_up_split_from",
                        column: x => x.split_from,
                        principalSchema: "followups",
                        principalTable: "follow_up",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "history",
                schema: "followups",
                columns: table => new
                {
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_history", x => new { x.subject_id, x.event_id });
                    table.ForeignKey(
                        name: "FK_history_event_event_id",
                        column: x => x.event_id,
                        principalSchema: "followups",
                        principalTable: "event",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "action",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    chosen = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    estimate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    link = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_action", x => x.id);
                    table.ForeignKey(
                        name: "FK_action_estimate_estimate_id",
                        column: x => x.estimate_id,
                        principalSchema: "followups",
                        principalTable: "estimate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "issue",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    follow_up_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    catalog_issue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "text", nullable: false),
                    photos = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    resolution = table.Column<string>(type: "text", nullable: true),
                    action_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matched = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_issue", x => x.id);
                    table.ForeignKey(
                        name: "FK_issue_action_action_id",
                        column: x => x.action_id,
                        principalSchema: "followups",
                        principalTable: "action",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_issue_catalog_issue_catalog_issue_id",
                        column: x => x.catalog_issue_id,
                        principalSchema: "followups",
                        principalTable: "catalog_issue",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_issue_follow_up_follow_up_id",
                        column: x => x.follow_up_id,
                        principalSchema: "followups",
                        principalTable: "follow_up",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_action_estimate_id",
                schema: "followups",
                table: "action",
                column: "estimate_id");

            migrationBuilder.CreateIndex(
                name: "IX_follow_up_split_from",
                schema: "followups",
                table: "follow_up",
                column: "split_from");

            migrationBuilder.CreateIndex(
                name: "IX_history_event_id",
                schema: "followups",
                table: "history",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "IX_issue_action_id",
                schema: "followups",
                table: "issue",
                column: "action_id");

            migrationBuilder.CreateIndex(
                name: "IX_issue_catalog_issue_id",
                schema: "followups",
                table: "issue",
                column: "catalog_issue_id");

            migrationBuilder.CreateIndex(
                name: "IX_issue_follow_up_id",
                schema: "followups",
                table: "issue",
                column: "follow_up_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "history",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "issue",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "action",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "follow_up",
                schema: "followups");

            migrationBuilder.DropTable(
                name: "estimate",
                schema: "followups");
        }
    }
}
