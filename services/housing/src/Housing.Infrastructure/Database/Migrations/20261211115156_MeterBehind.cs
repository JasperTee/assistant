using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Housing.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class MeterBehind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "behind_room_id",
                table: "meters",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_meters_behind_room_id",
                table: "meters",
                column: "behind_room_id");

            migrationBuilder.AddForeignKey(
                name: "fk_meters_rooms_behind_room_id",
                table: "meters",
                column: "behind_room_id",
                principalTable: "rooms",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_meters_rooms_behind_room_id",
                table: "meters");

            migrationBuilder.DropIndex(
                name: "ix_meters_behind_room_id",
                table: "meters");

            migrationBuilder.DropColumn(
                name: "behind_room_id",
                table: "meters");
        }
    }
}
