using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseInventory.Data.Migrations
{
    /// <summary>Инвентаризация, резервирование и отмена проведения документов.</summary>
    public partial class InventoryReservationCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Reserved",
                table: "StockBalances",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsInventory",
                table: "MovementDocuments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "MovementDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledByUserId",
                table: "MovementDocuments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "MovementDocuments",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockBalances_Reserved",
                table: "StockBalances",
                sql: "\"Reserved\" >= 0 AND \"Reserved\" <= \"Quantity\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_StockBalances_Reserved", table: "StockBalances");
            migrationBuilder.DropColumn(name: "Reserved", table: "StockBalances");
            migrationBuilder.DropColumn(name: "IsInventory", table: "MovementDocuments");
            migrationBuilder.DropColumn(name: "CancelledAt", table: "MovementDocuments");
            migrationBuilder.DropColumn(name: "CancelledByUserId", table: "MovementDocuments");
            migrationBuilder.DropColumn(name: "CancelReason", table: "MovementDocuments");
        }
    }
}
