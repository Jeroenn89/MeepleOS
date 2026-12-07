using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261207010000_AddBoardgamePhotoSearches")]
public sealed class AddBoardgamePhotoSearches : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BoardgamePhotoSearchAttempts",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                StartedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_BoardgamePhotoSearchAttempts", x => x.Id));
        migrationBuilder.CreateIndex("IX_BoardgamePhotoSearchAttempts_StartedUtc", "BoardgamePhotoSearchAttempts", "StartedUtc");
        migrationBuilder.CreateTable(
            name: "BoardgamePhotoSearches",
            columns: table => new
            {
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                BoardGameId = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", nullable: false),
                CandidatesJson = table.Column<string>(type: "TEXT", nullable: true),
                LastAttemptUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                Error = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BoardgamePhotoSearches", x => new { x.AccountId, x.BoardGameId });
                table.ForeignKey("FK_BoardgamePhotoSearches_AspNetUsers_AccountId", x => x.AccountId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_BoardgamePhotoSearches_Boardgames_BoardGameId", x => x.BoardGameId,
                    "Boardgames", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_BoardgamePhotoSearches_BoardGameId", "BoardgamePhotoSearches", "BoardGameId");
        migrationBuilder.CreateIndex("IX_BoardgamePhotoSearches_Status_LastAttemptUtc", "BoardgamePhotoSearches", new[] { "Status", "LastAttemptUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("BoardgamePhotoSearchAttempts");
        migrationBuilder.DropTable("BoardgamePhotoSearches");
    }
}
