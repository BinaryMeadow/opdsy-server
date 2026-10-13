using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUndecodablePagesFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasUndecodablePages",
                table: "LibraryFiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasUndecodablePages",
                table: "LibraryFiles");
        }
    }
}
