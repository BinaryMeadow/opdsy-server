using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class SearchFacetsAndGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LibraryFiles_PublicationId",
                table: "LibraryFiles");

            migrationBuilder.CreateTable(
                name: "ReadingProgress",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    PublicationId = table.Column<int>(type: "INTEGER", nullable: false),
                    Document = table.Column<string>(type: "TEXT", nullable: true),
                    Progression = table.Column<double>(type: "REAL", nullable: true),
                    Modified = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadingProgress", x => new { x.UserId, x.PublicationId });
                    table.ForeignKey(
                        name: "FK_ReadingProgress_Publications_PublicationId",
                        column: x => x.PublicationId,
                        principalTable: "Publications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReadingProgress_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Publications_Language",
                table: "Publications",
                column: "Language");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryFiles_PublicationId_IsMissing_LibraryId_MediaType",
                table: "LibraryFiles",
                columns: new[] { "PublicationId", "IsMissing", "LibraryId", "MediaType" });

            migrationBuilder.CreateIndex(
                name: "IX_ReadingProgress_PublicationId",
                table: "ReadingProgress",
                column: "PublicationId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingProgress_UserId_Progression",
                table: "ReadingProgress",
                columns: new[] { "UserId", "Progression" });

            migrationBuilder.CreateIndex(
                name: "IX_ReadingProgress_UserId_UpdatedAt",
                table: "ReadingProgress",
                columns: new[] { "UserId", "UpdatedAt" });

            migrationBuilder.Sql(
                "CREATE VIRTUAL TABLE PublicationSearch USING fts5(title, subtitle, contributors, series, subjects, publisher, description, tokenize = 'unicode61 remove_diacritics 2', prefix = '2 3');");

            migrationBuilder.Sql(
                "CREATE TRIGGER Publications_SearchDelete AFTER DELETE ON Publications BEGIN DELETE FROM PublicationSearch WHERE rowid = old.Id; END;");

            migrationBuilder.Sql(
                "DELETE FROM Settings WHERE Key = 'search-index-version';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Publications_SearchDelete;");

            migrationBuilder.Sql("DROP TABLE IF EXISTS PublicationSearch;");

            migrationBuilder.Sql("DELETE FROM Settings WHERE Key = 'search-index-version';");

            migrationBuilder.DropTable(
                name: "ReadingProgress");

            migrationBuilder.DropIndex(
                name: "IX_Publications_Language",
                table: "Publications");

            migrationBuilder.DropIndex(
                name: "IX_LibraryFiles_PublicationId_IsMissing_LibraryId_MediaType",
                table: "LibraryFiles");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryFiles_PublicationId",
                table: "LibraryFiles",
                column: "PublicationId");
        }
    }
}
