using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261207040000_RemoveBoardgameOriginalPhoto")]
public sealed class RemoveBoardgameOriginalPhoto : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE \"AccountBoardgames\" DROP COLUMN \"OriginalPhoto\";");
        migrationBuilder.Sql("ALTER TABLE \"AccountBoardgames\" DROP COLUMN \"OriginalPhotoContentType\";");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("OriginalPhoto", "AccountBoardgames", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("OriginalPhotoContentType", "AccountBoardgames", type: "TEXT", nullable: true);
    }
}
