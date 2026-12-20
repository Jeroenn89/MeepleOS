using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261220010000_TrackBoardgameCreator")]
public sealed class TrackBoardgameCreator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("CreatedByAccountId", "Boardgames", type: "TEXT", nullable: true);
        migrationBuilder.CreateIndex("IX_Boardgames_CreatedByAccountId", "Boardgames", "CreatedByAccountId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_Boardgames_CreatedByAccountId", "Boardgames");
        migrationBuilder.DropColumn("CreatedByAccountId", "Boardgames");
    }
}
