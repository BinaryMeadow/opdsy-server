using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class LibraryScanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "Added",
                table: "Publications",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "ExtractedMetadata",
                table: "Publications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UnavailableSince",
                table: "Publications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastSeenScanId",
                table: "LibraryFiles",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MissingSince",
                table: "LibraryFiles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExcludePatterns",
                table: "Libraries",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "IncludePatterns",
                table: "Libraries",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "IsOffline",
                table: "Libraries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "LibraryScans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LibraryId = table.Column<int>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    FilesProcessed = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LibraryScans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LibraryScans_Libraries_LibraryId",
                        column: x => x.LibraryId,
                        principalTable: "Libraries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MetadataOverrides",
                columns: table => new
                {
                    PublicationId = table.Column<int>(type: "INTEGER", nullable: false),
                    Metadata = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetadataOverrides", x => x.PublicationId);
                    table.ForeignKey(
                        name: "FK_MetadataOverrides_Publications_PublicationId",
                        column: x => x.PublicationId,
                        principalTable: "Publications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Publications_Added",
                table: "Publications",
                column: "Added");

            migrationBuilder.CreateIndex(
                name: "IX_Publications_UnavailableSince",
                table: "Publications",
                column: "UnavailableSince");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryFiles_IsMissing_MissingSince",
                table: "LibraryFiles",
                columns: new[] { "IsMissing", "MissingSince" });

            migrationBuilder.CreateIndex(
                name: "IX_LibraryScans_LibraryId_CompletedAt",
                table: "LibraryScans",
                columns: new[] { "LibraryId", "CompletedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LibraryScans");

            migrationBuilder.DropTable(
                name: "MetadataOverrides");

            migrationBuilder.DropIndex(
                name: "IX_Publications_Added",
                table: "Publications");

            migrationBuilder.DropIndex(
                name: "IX_Publications_UnavailableSince",
                table: "Publications");

            migrationBuilder.DropIndex(
                name: "IX_LibraryFiles_IsMissing_MissingSince",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "Added",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "ExtractedMetadata",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "UnavailableSince",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "LastSeenScanId",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "MissingSince",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "ExcludePatterns",
                table: "Libraries");

            migrationBuilder.DropColumn(
                name: "IncludePatterns",
                table: "Libraries");

            migrationBuilder.DropColumn(
                name: "IsOffline",
                table: "Libraries");
        }
    }
}
