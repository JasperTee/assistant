using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TelegramApp.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class MoveInRule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "move_ins_on",
                table: "housing_owners",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "move_ins_on",
                table: "housing_owners");
        }
    }
}
