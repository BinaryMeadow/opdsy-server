using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class LibraryKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "Libraries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Libraries");
        }
    }
}
