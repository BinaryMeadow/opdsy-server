using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class LibraryOrganisation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FolderPath",
                table: "LibraryFiles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LibraryFiles_LibraryId_FolderPath",
                table: "LibraryFiles",
                columns: new[] { "LibraryId", "FolderPath" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LibraryFiles_LibraryId_FolderPath",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "FolderPath",
                table: "LibraryFiles");
        }
    }
}
