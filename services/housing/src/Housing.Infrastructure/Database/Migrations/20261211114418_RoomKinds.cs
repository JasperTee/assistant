using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Housing.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class RoomKinds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "rooms",
                type: "text",
                nullable: false,
                defaultValue: "Room");

            migrationBuilder.AddColumn<string[]>(
                name: "room_kinds",
                table: "charge_types",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kind",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "room_kinds",
                table: "charge_types");
        }
    }
}
