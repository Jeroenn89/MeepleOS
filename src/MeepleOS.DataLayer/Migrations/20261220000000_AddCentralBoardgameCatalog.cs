using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261220000000_AddCentralBoardgameCatalog")]
public sealed class AddCentralBoardgameCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("Description", "Boardgames", type: "TEXT", maxLength: 4000, nullable: true);
        migrationBuilder.AddColumn<bool>("IsPublishedInCatalog", "Boardgames", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.CreateIndex("IX_Boardgames_IsPublishedInCatalog_Name", "Boardgames", new[] { "IsPublishedInCatalog", "Name" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_Boardgames_IsPublishedInCatalog_Name", "Boardgames");
        migrationBuilder.DropColumn("IsPublishedInCatalog", "Boardgames");
        migrationBuilder.DropColumn("Description", "Boardgames");
    }
}
