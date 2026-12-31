using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure.Postgres.Migrations;

/// <summary>FirstLoadPhotos put one follow-up's four photos on its first issue. This puts each on the issue it shows. Changes no table.</summary>
[DbContext(typeof(FollowUpsDb))]
[Migration("20261231151500_FirstLoadPhotosSorted")]
public partial class FirstLoadPhotosSorted : Migration
{
    private const string
        Basket = Folder + "66cbd557-2842-4aaf-9386-3987cf05ac9d.jpg", Crack = Folder + "7dd4d34f-84d9-4e76-a017-83c5491fc1a1.jpg",
        Cell = Folder + "fb53363c-759f-4d14-b25f-28a548083ed9.jpg", Light = Folder + "3a792a5b-f13d-4342-b9ee-0c167c5d7e56.jpg",
        Folder = "87756ba6-124c-47d4-ac14-9ff152685304/";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        Set(migrationBuilder, "Salt cell needs", [Basket, Crack, Cell, Light], [Cell]);
        Set(migrationBuilder, "Inspect cell light", [], [Light]);
        Set(migrationBuilder, "Pump basket needs", [], [Basket, Crack]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        Set(migrationBuilder, "Pump basket needs", [Basket, Crack], []);
        Set(migrationBuilder, "Inspect cell light", [Light], []);
        Set(migrationBuilder, "Salt cell needs", [Cell], [Basket, Crack, Cell, Light]);
    }

    private static void Set(MigrationBuilder migrationBuilder, string note, string[] from, string[] to) => migrationBuilder.Sql(
        $"update followups.issue set photos = '{Json(to)}' where follow_up_id = '01a29ea1-b2bc-7021-a306-6292a08c7364' and note like '{note}%' and photos = '{Json(from)}'");

    private static string Json(string[] photos) => $"[{string.Join(", ", photos.Select(p => $"{{\"key\": \"{p}\"}}"))}]";
}
