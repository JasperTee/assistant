using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TelegramApp.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class LlmAndWords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "llm_spending",
                columns: table => new
                {
                    month = table.Column<DateOnly>(type: "date", nullable: false),
                    cost = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_llm_spending", x => x.month);
                });

            migrationBuilder.CreateTable(
                name: "translations",
                columns: table => new
                {
                    language = table.Column<string>(type: "text", nullable: false),
                    english = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_translations", x => new { x.language, x.english });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "llm_spending");

            migrationBuilder.DropTable(
                name: "translations");
        }
    }
}
