using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class ComicPageIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PageIndexes",
                columns: table => new
                {
                    LibraryFileId = table.Column<int>(type: "INTEGER", nullable: false),
                    Signature = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    IsSolid = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageIndexes", x => x.LibraryFileId);
                    table.ForeignKey(
                        name: "FK_PageIndexes_LibraryFiles_LibraryFileId",
                        column: x => x.LibraryFileId,
                        principalTable: "LibraryFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PageEntries",
                columns: table => new
                {
                    LibraryFileId = table.Column<int>(type: "INTEGER", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    EntryName = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    MediaType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: true),
                    Height = table.Column<int>(type: "INTEGER", nullable: true),
                    Length = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageEntries", x => new { x.LibraryFileId, x.Index });
                    table.ForeignKey(
                        name: "FK_PageEntries_PageIndexes_LibraryFileId",
                        column: x => x.LibraryFileId,
                        principalTable: "PageIndexes",
                        principalColumn: "LibraryFileId",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PageEntries");

            migrationBuilder.DropTable(
                name: "PageIndexes");
        }
    }
}
