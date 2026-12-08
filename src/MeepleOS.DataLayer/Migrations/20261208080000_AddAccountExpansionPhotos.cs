using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeepleOS.DataLayer.Migrations;

[DbContext(typeof(MeepleDbContext))]
[Migration("20261208080000_AddAccountExpansionPhotos")]
public sealed class AddAccountExpansionPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountExpansionPhotos",
            columns: table => new
            {
                AccountId = table.Column<string>(type: "TEXT", nullable: false),
                ExpansionId = table.Column<int>(type: "INTEGER", nullable: false),
                Photo = table.Column<byte[]>(type: "BLOB", nullable: false),
                PhotoContentType = table.Column<string>(type: "TEXT", nullable: false),
                PhotoVersion = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountExpansionPhotos", x => new { x.AccountId, x.ExpansionId });
                table.ForeignKey("FK_AccountExpansionPhotos_AspNetUsers_AccountId", x => x.AccountId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_AccountExpansionPhotos_GameExpansions_ExpansionId", x => x.ExpansionId,
                    "GameExpansions", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_AccountExpansionPhotos_ExpansionId",
            "AccountExpansionPhotos", "ExpansionId");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("AccountExpansionPhotos");
}
