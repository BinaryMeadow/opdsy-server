using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class LibraryExcludeFromAuthors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ExcludeFromAuthors",
                table: "Libraries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExcludeFromAuthors",
                table: "Libraries");
        }
    }
}
