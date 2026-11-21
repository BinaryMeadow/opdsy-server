using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class LibraryPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Position",
                table: "Libraries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                "UPDATE Libraries SET Position = (SELECT COUNT(*) FROM Libraries AS other WHERE other.Name COLLATE NOCASE < Libraries.Name COLLATE NOCASE OR (other.Name COLLATE NOCASE = Libraries.Name COLLATE NOCASE AND other.Id < Libraries.Id));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Position",
                table: "Libraries");
        }
    }
}
