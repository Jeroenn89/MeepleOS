using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208050000_AddDefaultBoardgamePhotos")]
public sealed class AddDefaultBoardgamePhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("DefaultPhoto", "Boardgames", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("DefaultPhotoContentType", "Boardgames", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<string>("DefaultPhotoVersion", "Boardgames", type: "TEXT", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("DefaultPhotoVersion", "Boardgames");
        migrationBuilder.DropColumn("DefaultPhotoContentType", "Boardgames");
        migrationBuilder.DropColumn("DefaultPhoto", "Boardgames");
    }
}
