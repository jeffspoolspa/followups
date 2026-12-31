using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Postgres.Migrations;

/// <summary>The follow-ups loaded from Airtable on 12/29 came in without the technicians' photos. Adds them, once. Changes no table,
/// and leaves alone an issue that has photos.</summary>
[DbContext(typeof(FollowUpsDb))]
[Migration("20261231150000_FirstLoadPhotos")]
public partial class FirstLoadPhotos : Migration
{
    /// <summary>Note is how the issue's note starts, where the follow-up has more than one issue.</summary>
    private static readonly (string FollowUp, string Note, string[] Photos)[] Missing =
    [
        ("01a23d09-8f39-7ec6-9078-50f65310bd50", "", ["48a5c148-9891-4f56-8361-56be9fc17fa0/7e7e4bcc-7758-42a7-964c-9845e35b94b8.jpg"]),
        ("01a299a1-a69d-78e9-a1a0-07863d02bf13", "", ["38945116-934e-479b-bc0f-7232bc3f29eb/ceac6de4-69c1-49f1-8bf9-1eca337c7fc5.jpg"]),
        ("01a299b5-182c-7bca-9024-e004521df904", "", ["87756ba6-124c-47d4-ac14-9ff152685304/ae79f89a-8893-4697-b83b-8c46f139dbdb.jpg"]),
        ("01a29a5f-8efb-7ec5-b937-74100fdb9a81", "Salt strips", ["38945116-934e-479b-bc0f-7232bc3f29eb/7bcabe8c-5b4b-491d-a780-d1be3fe7df90.jpg"]),
        ("01a29ea1-b2bc-7021-a306-6292a08c7364", "Salt cell needs",
        [
            "87756ba6-124c-47d4-ac14-9ff152685304/66cbd557-2842-4aaf-9386-3987cf05ac9d.jpg",
            "87756ba6-124c-47d4-ac14-9ff152685304/7dd4d34f-84d9-4e76-a017-83c5491fc1a1.jpg",
            "87756ba6-124c-47d4-ac14-9ff152685304/fb53363c-759f-4d14-b25f-28a548083ed9.jpg",
            "87756ba6-124c-47d4-ac14-9ff152685304/3a792a5b-f13d-4342-b9ee-0c167c5d7e56.jpg",
        ]),
        ("01a29efa-84be-764e-85fc-e25135725c35", "", ["48a5c148-9891-4f56-8361-56be9fc17fa0/85421d7b-5668-472d-a447-14168493778a.jpg"]),
        ("01a2a461-b55f-7bec-b5a8-b50bdbccd640", "", ["48a5c148-9891-4f56-8361-56be9fc17fa0/fb5c8459-1a49-450e-9cff-e58d93291995.jpg"]),
        ("01a2a8cd-a346-7014-90ed-881da246da4a", "", ["38945116-934e-479b-bc0f-7232bc3f29eb/3a29b219-fa8e-4d91-9f50-d1aded1fbbda.jpg"]),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (followUp, note, photos) in Missing) Set(migrationBuilder, followUp, note, "[]", Json(photos));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (followUp, note, photos) in Missing) Set(migrationBuilder, followUp, note, Json(photos), "[]");
    }

    private static void Set(MigrationBuilder migrationBuilder, string followUp, string note, string from, string to) => migrationBuilder.Sql(
        $"update followups.issue set photos = '{to}' where follow_up_id = '{followUp}' and note like '{note}%' and photos = '{from}'");

    private static string Json(string[] photos) => $"[{string.Join(", ", photos.Select(p => $"{{\"key\": \"{p}\"}}"))}]";
}
