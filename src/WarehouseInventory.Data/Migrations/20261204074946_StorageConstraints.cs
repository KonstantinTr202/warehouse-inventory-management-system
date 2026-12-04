using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseInventory.Data.Migrations
{
    /// <inheritdoc />
    public partial class StorageConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_CellId",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_CellId",
                table: "Products",
                column: "CellId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_MinQuantity",
                table: "Products",
                sql: "\"MinQuantity\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovementLines_Quantity",
                table: "MovementLines",
                sql: "\"Quantity\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Cells_Capacity",
                table: "Cells",
                sql: "\"Capacity\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_CellId",
                table: "Products");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_MinQuantity",
                table: "Products");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MovementLines_Quantity",
                table: "MovementLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Cells_Capacity",
                table: "Cells");

            migrationBuilder.CreateIndex(
                name: "IX_Products_CellId",
                table: "Products",
                column: "CellId");
        }
    }
}
