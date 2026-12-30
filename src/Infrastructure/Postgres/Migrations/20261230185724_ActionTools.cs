using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Postgres.Migrations
{
    /// <summary>"Needs an estimate" becomes the tool: yes creates an estimate, no a quality control visit. Actions already on follow-ups keep a copy of
    /// their catalog action, so that changes too.</summary>
    public partial class ActionTools : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "tool", schema: "followups", table: "catalog_action", type: "text", nullable: false, defaultValue: "CreateEstimate");
            migrationBuilder.Sql("update followups.catalog_action set tool = 'CreateQualityControl' where not needs_estimate");
            migrationBuilder.Sql("alter table followups.catalog_action alter column tool drop default");
            migrationBuilder.DropColumn(name: "needs_estimate", schema: "followups", table: "catalog_action");

            const string tool = "jsonb_build_object('tool', case when ({0}->>'needsEstimate')::boolean then 'CreateEstimate' else 'CreateQualityControl' end)";
            Copies(migrationBuilder, "needsEstimate", tool);
        }

        /// <summary>The two newer tools have no estimate either, so they go back to "no".</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "needs_estimate", schema: "followups", table: "catalog_action", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.Sql("update followups.catalog_action set needs_estimate = (tool = 'CreateEstimate')");
            migrationBuilder.Sql("alter table followups.catalog_action alter column needs_estimate drop default");
            migrationBuilder.DropColumn(name: "tool", schema: "followups", table: "catalog_action");
            Copies(migrationBuilder, "tool", "jsonb_build_object('needsEstimate', {0}->>'tool' = 'CreateEstimate')");
        }

        private static void Copies(MigrationBuilder migrationBuilder, string from, string to)
        {
            string Changed(string row) => $"({row} - '{from}') || {to.Replace("{0}", row)}";
            migrationBuilder.Sql($"update followups.action set chosen = {Changed("chosen")} where chosen ? '{from}'");
            migrationBuilder.Sql($"""
                update followups.issue set matched = (select jsonb_agg(case when a ? '{from}' then {Changed("a")} else a end order by at) from jsonb_array_elements(matched) with ordinality as m(a, at))
                where matched @? '$[*].{from}'
                """);
        }
    }
}
