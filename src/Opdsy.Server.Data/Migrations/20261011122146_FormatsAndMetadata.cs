using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class FormatsAndMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "Tags",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Accessibility",
                table: "Publications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Duration",
                table: "Publications",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Groups",
                table: "Publications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NumberOfPages",
                table: "Publications",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReadingProgression",
                table: "Publications",
                type: "TEXT",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FilesFailed",
                table: "LibraryScans",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ExtractionVersion",
                table: "LibraryFiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Position",
                table: "LibraryFiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ScanError",
                table: "LibraryFiles",
                type: "TEXT",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Code",
                table: "Tags");

            migrationBuilder.DropColumn(
                name: "Accessibility",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "Duration",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "Groups",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "NumberOfPages",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "ReadingProgression",
                table: "Publications");

            migrationBuilder.DropColumn(
                name: "FilesFailed",
                table: "LibraryScans");

            migrationBuilder.DropColumn(
                name: "ExtractionVersion",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "Position",
                table: "LibraryFiles");

            migrationBuilder.DropColumn(
                name: "ScanError",
                table: "LibraryFiles");
        }
    }
}
