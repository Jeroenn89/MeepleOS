using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208070000_AddExpansionPhotoSearches")]
public sealed class AddExpansionPhotoSearches : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ExpansionPhotoSearches",
            columns: table => new
            {
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                ExpansionId = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", nullable: false),
                CandidatesJson = table.Column<string>(type: "TEXT", nullable: true),
                LastAttemptUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                Error = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExpansionPhotoSearches", x => new { x.AccountId, x.ExpansionId });
                table.ForeignKey("FK_ExpansionPhotoSearches_AspNetUsers_AccountId", x => x.AccountId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_ExpansionPhotoSearches_GameExpansions_ExpansionId", x => x.ExpansionId,
                    "GameExpansions", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_ExpansionPhotoSearches_ExpansionId", "ExpansionPhotoSearches", "ExpansionId");
        migrationBuilder.CreateIndex("IX_ExpansionPhotoSearches_Status_LastAttemptUtc", "ExpansionPhotoSearches",
            new[] { "Status", "LastAttemptUtc" });
        migrationBuilder.CreateTable(
            name: "ExpansionPhotoCandidates",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                ExpansionId = table.Column<int>(type: "INTEGER", nullable: false),
                SourceUrl = table.Column<string>(type: "TEXT", nullable: false),
                Image = table.Column<byte[]>(type: "BLOB", nullable: false),
                ContentType = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExpansionPhotoCandidates", x => x.Id);
                table.ForeignKey("FK_ExpansionPhotoCandidates_ExpansionPhotoSearches_AccountId_ExpansionId",
                    x => new { x.AccountId, x.ExpansionId }, "ExpansionPhotoSearches",
                    new[] { "AccountId", "ExpansionId" }, onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_ExpansionPhotoCandidates_AccountId_ExpansionId",
            "ExpansionPhotoCandidates", new[] { "AccountId", "ExpansionId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ExpansionPhotoCandidates");
        migrationBuilder.DropTable("ExpansionPhotoSearches");
    }
}
