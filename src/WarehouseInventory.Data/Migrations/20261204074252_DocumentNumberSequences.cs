using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseInventory.Data.Migrations
{
    /// <inheritdoc />
    public partial class DocumentNumberSequences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence<int>(
                name: "seq_receipt_number");

            migrationBuilder.CreateSequence<int>(
                name: "seq_shipment_number");
            migrationBuilder.Sql(@"
                SELECT setval('""seq_receipt_number""', COALESCE((SELECT MAX(CAST(regexp_replace(""Number"", '\D', '', 'g') AS integer)) FROM ""MovementDocuments"" WHERE ""Type"" = 'Receipt'), 0) + 1, false);
                SELECT setval('""seq_shipment_number""', COALESCE((SELECT MAX(CAST(regexp_replace(""Number"", '\D', '', 'g') AS integer)) FROM ""MovementDocuments"" WHERE ""Type"" = 'Shipment'), 0) + 1, false);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropSequence(
                name: "seq_receipt_number");

            migrationBuilder.DropSequence(
                name: "seq_shipment_number");
        }
    }
}
