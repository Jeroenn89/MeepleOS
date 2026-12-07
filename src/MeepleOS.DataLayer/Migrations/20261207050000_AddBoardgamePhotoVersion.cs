using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261207050000_AddBoardgamePhotoVersion")]
public sealed class AddBoardgamePhotoVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("PhotoVersion", "AccountBoardgames", type: "TEXT", nullable: true);
        migrationBuilder.Sql("UPDATE \"AccountBoardgames\" SET \"PhotoVersion\" = lower(hex(randomblob(16))) WHERE \"Photo\" IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PhotoVersion", "AccountBoardgames");
    }
}
