using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208090000_AddExpansionOwnership")]
public sealed class AddExpansionOwnership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountExpansions",
            columns: table => new
            {
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                ExpansionId = table.Column<int>(type: "INTEGER", nullable: false),
                IsOwned = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountExpansions", x => new { x.AccountId, x.ExpansionId });
                table.ForeignKey("FK_AccountExpansions_AspNetUsers_AccountId", x => x.AccountId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_AccountExpansions_GameExpansions_ExpansionId", x => x.ExpansionId,
                    "GameExpansions", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_AccountExpansions_ExpansionId", "AccountExpansions", "ExpansionId");
        migrationBuilder.Sql("""
            INSERT INTO AccountExpansions (AccountId, ExpansionId, IsOwned)
            SELECT a.AccountId, e.Id, a.IsOwned
            FROM AccountBoardgames AS a
            JOIN GameExpansions AS e ON e.BoardGameId = a.BoardGameId
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("AccountExpansions");
}
