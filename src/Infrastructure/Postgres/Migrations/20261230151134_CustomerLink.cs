using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class CustomerLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "link_key",
                schema: "followups",
                table: "follow_up",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_follow_up_link_key",
                schema: "followups",
                table: "follow_up",
                column: "link_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_follow_up_link_key",
                schema: "followups",
                table: "follow_up");

            migrationBuilder.DropColumn(
                name: "link_key",
                schema: "followups",
                table: "follow_up");
        }
    }
}
