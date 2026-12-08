using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208030000_AddPlayerPhotoVersion")]
public sealed class AddPlayerPhotoVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("PhotoVersion", "AccountPlayers", type: "TEXT", nullable: true);
        migrationBuilder.Sql("UPDATE \"AccountPlayers\" SET \"PhotoVersion\" = lower(hex(randomblob(16))) WHERE \"Photo\" IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PhotoVersion", "AccountPlayers");
    }
}
