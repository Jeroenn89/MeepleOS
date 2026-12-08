using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208060000_AddExpansionPhotos")]
public sealed class AddExpansionPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("Photo", "GameExpansions", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("PhotoContentType", "GameExpansions", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<string>("PhotoVersion", "GameExpansions", type: "TEXT", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PhotoVersion", "GameExpansions");
        migrationBuilder.DropColumn("PhotoContentType", "GameExpansions");
        migrationBuilder.DropColumn("Photo", "GameExpansions");
    }
}
