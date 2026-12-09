using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Housing.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                table: "invoices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // invoices made before this migration take their room's owner
            migrationBuilder.Sql(
                "UPDATE invoices SET owner_id = areas.owner_id FROM rooms JOIN areas ON areas.id = rooms.area_id WHERE rooms.id = invoices.room_id;");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_owner_id_number",
                table: "invoices",
                columns: new[] { "owner_id", "number" },
                unique: true,
                filter: "number IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_invoices_people_owner_id",
                table: "invoices",
                column: "owner_id",
                principalTable: "people",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_invoices_people_owner_id",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_owner_id_number",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "owner_id",
                table: "invoices");
        }
    }
}
