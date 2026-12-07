using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261207030000_AddBoardgameOriginalPhoto")]
public sealed class AddBoardgameOriginalPhoto : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("OriginalPhoto", "AccountBoardgames", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("OriginalPhotoContentType", "AccountBoardgames", type: "TEXT", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("OriginalPhoto", "AccountBoardgames");
        migrationBuilder.DropColumn("OriginalPhotoContentType", "AccountBoardgames");
    }
}
