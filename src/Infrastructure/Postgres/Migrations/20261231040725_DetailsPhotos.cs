using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class DetailsPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "details_photo",
                schema: "followups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    jpeg = table.Column<byte[]>(type: "bytea", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_details_photo", x => x.id);
                });

            // What's included was one thing on each line. Those are bullets now, like any other
            migrationBuilder.Sql("""
                update followups.details_template set sections = (
                    select jsonb_agg(case when s->>'about' = 'WhatsIncluded'
                        then jsonb_set(s, '{text}', to_jsonb('- ' || replace(s->>'text', E'\n', E'\n- '))) else s end order by at)
                    from jsonb_array_elements(sections) with ordinality as x(s, at));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "details_photo",
                schema: "followups");
        }
    }
}
