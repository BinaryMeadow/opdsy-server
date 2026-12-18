using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opdsy.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class UserCollections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Collections_Name",
                table: "Collections");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Collections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HomeOrder",
                table: "Collections",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OwnerUserId",
                table: "Collections",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ShowOnHome",
                table: "Collections",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "Uid",
                table: "Collections",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AddedAt",
                table: "CollectionItems",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // Existing collections were curated by administrators. Each goes to the user who created it,
            // then to the first administrator, then to the first user. With no users left nobody could see them.
            migrationBuilder.Sql(
                """
                UPDATE Collections SET OwnerUserId = COALESCE(
                    (SELECT a.UserId FROM AuditEvents a JOIN Users u ON u.Id = a.UserId
                     WHERE a.Type = 'collection.created' AND a.Detail LIKE 'Created collection ' || Collections.Id || ' %'
                     ORDER BY a.Id LIMIT 1),
                    (SELECT MIN(Id) FROM Users WHERE IsAdmin = 1),
                    (SELECT MIN(Id) FROM Users),
                    0);
                """);
            migrationBuilder.Sql("DELETE FROM Collections WHERE OwnerUserId NOT IN (SELECT Id FROM Users);");
            migrationBuilder.Sql(
                """
                UPDATE Collections SET Uid =
                    hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-'
                    || substr('89AB', 1 + (abs(random()) % 4), 1) || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6));
                """);
            migrationBuilder.Sql("UPDATE CollectionItems SET AddedAt = (SELECT c.CreatedAt FROM Collections c WHERE c.Id = CollectionItems.CollectionId);");

            migrationBuilder.CreateIndex(
                name: "IX_Collections_OwnerUserId_DeletedAt",
                table: "Collections",
                columns: new[] { "OwnerUserId", "DeletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Collections_Uid",
                table: "Collections",
                column: "Uid",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Collections_Users_OwnerUserId",
                table: "Collections",
                column: "OwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Collections_Users_OwnerUserId",
                table: "Collections");

            migrationBuilder.DropIndex(
                name: "IX_Collections_OwnerUserId_DeletedAt",
                table: "Collections");

            migrationBuilder.DropIndex(
                name: "IX_Collections_Uid",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "HomeOrder",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "ShowOnHome",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "Uid",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "AddedAt",
                table: "CollectionItems");

            migrationBuilder.CreateIndex(
                name: "IX_Collections_Name",
                table: "Collections",
                column: "Name",
                unique: true);
        }
    }
}
