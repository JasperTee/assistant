using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TelegramApp.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class HousingOwnerId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "housing_owners",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_housing_owners", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "housing_owners");
        }
    }
}
