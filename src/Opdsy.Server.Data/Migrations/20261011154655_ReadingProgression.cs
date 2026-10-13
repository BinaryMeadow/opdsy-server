using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReadingProgression : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadingProgress_UserId_Progression",
                table: "ReadingProgress");

            migrationBuilder.AlterColumn<long>(
                name: "Modified",
                table: "ReadingProgress",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT");

            migrationBuilder.AddColumn<bool>(
                name: "IsFinished",
                table: "ReadingProgress",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Page",
                table: "ReadingProgress",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE ReadingProgress SET "
                + "Modified = COALESCE(CAST(strftime('%s', Modified) AS INTEGER), 0) * 10000000 + 621355968000000000, "
                + "IsFinished = COALESCE(Progression >= 1, 0) "
                + "WHERE typeof(Modified) = 'text';");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingProgress_UserId_IsFinished_UpdatedAt",
                table: "ReadingProgress",
                columns: new[] { "UserId", "IsFinished", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadingProgress_UserId_IsFinished_UpdatedAt",
                table: "ReadingProgress");

            migrationBuilder.DropColumn(
                name: "IsFinished",
                table: "ReadingProgress");

            migrationBuilder.DropColumn(
                name: "Page",
                table: "ReadingProgress");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "Modified",
                table: "ReadingProgress",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER");

            migrationBuilder.Sql(
                "UPDATE ReadingProgress SET "
                + "Modified = strftime('%Y-%m-%d %H:%M:%S', (CAST(Modified AS INTEGER) - 621355968000000000) / 10000000, 'unixepoch') || '+00:00' "
                + "WHERE Modified NOT LIKE '%-%';");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingProgress_UserId_Progression",
                table: "ReadingProgress",
                columns: new[] { "UserId", "Progression" });
        }
    }
}
