using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261207020000_AddBoardgamePhotoCandidates")]
public sealed class AddBoardgamePhotoCandidates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BoardgamePhotoCandidates",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                BoardGameId = table.Column<int>(type: "INTEGER", nullable: false),
                SourceUrl = table.Column<string>(type: "TEXT", nullable: false),
                Image = table.Column<byte[]>(type: "BLOB", nullable: false),
                ContentType = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BoardgamePhotoCandidates", x => x.Id);
                table.ForeignKey("FK_BoardgamePhotoCandidates_BoardgamePhotoSearches_AccountId_BoardGameId",
                    x => new { x.AccountId, x.BoardGameId }, "BoardgamePhotoSearches",
                    new[] { "AccountId", "BoardGameId" }, onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_BoardgamePhotoCandidates_AccountId_BoardGameId",
            "BoardgamePhotoCandidates", new[] { "AccountId", "BoardGameId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("BoardgamePhotoCandidates");
}
