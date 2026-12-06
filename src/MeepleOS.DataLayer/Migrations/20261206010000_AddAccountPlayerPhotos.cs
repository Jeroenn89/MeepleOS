using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261206010000_AddAccountPlayerPhotos")]
public sealed class AddAccountPlayerPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>("Photo", "AccountPlayers", type: "BLOB", nullable: true);
        migrationBuilder.AddColumn<string>("PhotoContentType", "AccountPlayers", type: "TEXT", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("Photo", "AccountPlayers");
        migrationBuilder.DropColumn("PhotoContentType", "AccountPlayers");
    }
}
