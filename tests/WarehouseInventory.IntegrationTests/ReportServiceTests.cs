using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

[Collection("database")]
public class ReportServiceTests
{
    private readonly DatabaseFixture _fixture;

    public ReportServiceTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Turnover_OpeningPlusMovementsEqualsClosing_AndDocumentLinesAreAvailable()
    {
        var movements = new MovementService(_fixture.Factory);
        Guid productId;
        await using (var db = _fixture.Factory.Create())
        {
            var category = await db.Categories.FirstAsync();
            var warehouse = await db.Warehouses.FirstAsync();
            var code = $"R-{Guid.NewGuid().ToString("N")[..6]}";
            var cell = new Cell { WarehouseId = warehouse.Id, Code = code, Capacity = 1000 };
            var product = new Product
            {
                Sku = code,
                Name = "Отчётный товар",
                Unit = "кг",
                CategoryId = category.Id,
                CellId = cell.Id,
                Balance = new StockBalance { Quantity = 50 }
            };
            db.Cells.Add(cell);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            productId = product.Id;
        }

        var receipt = await movements.RegisterAsync(new MovementRequest(
            MovementType.Receipt, null, null, null, [new MovementLineRequest(productId, 30)]));
        await movements.RegisterAsync(new MovementRequest(
            MovementType.Shipment, null, null, null, [new MovementLineRequest(productId, 10)]));

        var today = DateTime.UtcNow.Date;
        var rows = await new ReportService(_fixture.Factory).GetTurnoverAsync(today, today);
        var row = rows.Single(x => x.Name == "Отчётный товар");

        Assert.Equal(50, row.Opening);
        Assert.Equal(30, row.Receipts);
        Assert.Equal(10, row.Shipments);
        Assert.Equal(70, row.Balance);

        var lines = await movements.GetDocumentLinesAsync(receipt.DocumentId!.Value);
        Assert.Equal(30, Assert.Single(lines).Quantity);
    }
}
