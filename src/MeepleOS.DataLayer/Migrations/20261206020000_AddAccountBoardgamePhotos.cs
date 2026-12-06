using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261206020000_AddAccountBoardgamePhotos")]
public sealed class AddAccountBoardgamePhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("Photo", "AccountBoardgames", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("PhotoContentType", "AccountBoardgames", type: "TEXT", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("Photo", "AccountBoardgames");
        migrationBuilder.DropColumn("PhotoContentType", "AccountBoardgames");
    }
}
