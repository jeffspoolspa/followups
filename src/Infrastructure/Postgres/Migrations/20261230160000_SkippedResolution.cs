using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Postgres.Migrations;

/// <summary>"Closed by the office" is now called skipped. Changes no table, only the rows that say it.</summary>
[DbContext(typeof(FollowUpsDb))]
[Migration("20261230160000_SkippedResolution")]
public partial class SkippedResolution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => Rename(migrationBuilder, "ClosedByOffice", "Skipped");

    protected override void Down(MigrationBuilder migrationBuilder) => Rename(migrationBuilder, "Skipped", "ClosedByOffice");

    private static void Rename(MigrationBuilder migrationBuilder, string from, string to)
    {
        migrationBuilder.Sql($"update followups.issue set resolution = '{to}' where resolution = '{from}'");
        migrationBuilder.Sql($"update followups.event set data = jsonb_set(data, '{{resolution}}', '\"{to}\"') where data->>'resolution' = '{from}'");
    }
}
