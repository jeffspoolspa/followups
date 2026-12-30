using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class LinkedVisit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "visit_kind",
                schema: "followups",
                table: "follow_up",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "visit_system",
                schema: "followups",
                table: "follow_up",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "visit_technician",
                schema: "followups",
                table: "follow_up",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "visit_kind",
                schema: "followups",
                table: "follow_up");

            migrationBuilder.DropColumn(
                name: "visit_system",
                schema: "followups",
                table: "follow_up");

            migrationBuilder.DropColumn(
                name: "visit_technician",
                schema: "followups",
                table: "follow_up");
        }
    }
}
