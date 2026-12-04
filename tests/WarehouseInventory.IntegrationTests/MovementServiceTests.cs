using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

[Collection("database")]
public class MovementServiceTests
{
    private readonly DatabaseFixture _fixture;
    private readonly MovementService _service;

    public MovementServiceTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
        _service = new MovementService(fixture.Factory);
    }

    private async Task<Product> CreateProductAsync(decimal quantity, decimal capacity = 100)
    {
        await using var db = _fixture.Factory.Create();
        var category = await db.Categories.FirstAsync();
        var warehouse = await db.Warehouses.FirstAsync();
        var code = $"T-{Guid.NewGuid().ToString("N")[..6]}";
        var cell = new Cell { WarehouseId = warehouse.Id, Code = code, Capacity = capacity };
        var product = new Product
        {
            Sku = code,
            Name = "Тестовый товар",
            CategoryId = category.Id,
            CellId = cell.Id,
            MinQuantity = 5,
            Balance = new StockBalance { Quantity = quantity }
        };
        db.Cells.Add(cell);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private async Task<decimal> GetBalanceAsync(Guid productId)
    {
        await using var db = _fixture.Factory.Create();
        return await db.StockBalances.Where(x => x.ProductId == productId).Select(x => x.Quantity).FirstAsync();
    }

    [Fact]
    public async Task Register_Receipt_IncreasesBalance()
    {
        var product = await CreateProductAsync(10);

        var result = await _service.RegisterAsync(new MovementRequest(
            MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 20)]));

        Assert.True(result.Success);
        Assert.Equal(30, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_ShipmentMoreThanBalance_IsRejectedAndBalanceStays()
    {
        var product = await CreateProductAsync(10);

        var result = await _service.RegisterAsync(new MovementRequest(
            MovementType.Shipment, null, null, null, [new MovementLineRequest(product.Id, 999)]));

        Assert.False(result.Success);
        Assert.Equal("INSUFFICIENT_STOCK", result.ErrorCode);
        Assert.Equal(10, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_ReceiptAboveCellCapacity_IsRejected()
    {
        var product = await CreateProductAsync(90, 100);

        var result = await _service.RegisterAsync(new MovementRequest(
            MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 20)]));

        Assert.False(result.Success);
        Assert.Equal("CELL_OVERFLOW", result.ErrorCode);
        Assert.Equal(90, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_SecondLineFails_RollsBackFirstLine()
    {
        var first = await CreateProductAsync(10);
        var second = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(new MovementRequest(
            MovementType.Shipment, null, null, null,
            [new MovementLineRequest(first.Id, 5), new MovementLineRequest(second.Id, 50)]));

        Assert.False(result.Success);
        Assert.Equal(10, await GetBalanceAsync(first.Id));
    }

    [Fact]
    public async Task Register_ParallelShipments_NeverMakeBalanceNegative()
    {
        var product = await CreateProductAsync(10);

        var tasks = Enumerable.Range(0, 8).Select(_ => _service.RegisterAsync(new MovementRequest(
            MovementType.Shipment, null, null, null, [new MovementLineRequest(product.Id, 3)])));
        var results = await Task.WhenAll(tasks);

        Assert.Equal(3, results.Count(x => x.Success));
        Assert.Equal(1, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_SameDocumentIdTwice_IsRejected()
    {
        var product = await CreateProductAsync(10);
        var id = Guid.NewGuid();
        var request = new MovementRequest(MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 5)], id);

        var first = await _service.RegisterAsync(request);
        var second = await _service.RegisterAsync(request);

        Assert.True(first.Success);
        Assert.Equal("DUPLICATE_DOCUMENT", second.ErrorCode);
        Assert.Equal(15, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_DocumentNumbers_GrowByType()
    {
        var product = await CreateProductAsync(10);

        var first = await _service.RegisterAsync(new MovementRequest(
            MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 1)]));
        var second = await _service.RegisterAsync(new MovementRequest(
            MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 1)]));

        Assert.StartsWith("ПР-", first.Number);
        Assert.True(string.CompareOrdinal(second.Number, first.Number) > 0);
    }

    [Fact]
    public async Task Register_ParallelDocuments_GetUniqueNumbers()
    {
        var product = await CreateProductAsync(0, 10_000);

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _service.RegisterAsync(
            new MovementRequest(MovementType.Receipt, null, null, null, [new MovementLineRequest(product.Id, 1)]))));

        Assert.All(results, x => Assert.True(x.Success, x.Message));
        Assert.Equal(20, results.Select(x => x.Number).Distinct().Count());
        Assert.Equal(20, await GetBalanceAsync(product.Id));
    }

    private static MovementRequest Receipt(Guid productId, decimal quantity, Guid? counterpartyId = null, Guid? userId = null, string? comment = null, Guid? documentId = null)
        => new(MovementType.Receipt, counterpartyId, userId, comment, [new MovementLineRequest(productId, quantity)], documentId);

    [Fact]
    public async Task Register_UnknownType_IsRejected()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(new MovementRequest(
            (MovementType)99, null, null, null, [new MovementLineRequest(product.Id, 1)]));

        Assert.Equal("INVALID_TYPE", result.ErrorCode);
    }

    [Fact]
    public async Task Register_UnknownUser_IsRejected()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, userId: Guid.NewGuid()));

        Assert.Equal("USER_NOT_FOUND", result.ErrorCode);
        Assert.Equal(1, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_UnknownCounterparty_IsRejected()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, counterpartyId: Guid.NewGuid()));

        Assert.Equal("COUNTERPARTY_NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task Register_ReceiptFromCustomer_IsRejected()
    {
        var product = await CreateProductAsync(1);
        await using var db = _fixture.Factory.Create();
        var customer = await db.Counterparties.FirstAsync(x => x.Kind == CounterpartyKind.Customer);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, counterpartyId: customer.Id));

        Assert.Equal("COUNTERPARTY_KIND_MISMATCH", result.ErrorCode);
        Assert.Equal(1, await GetBalanceAsync(product.Id));
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(1000000000)]
    public async Task Register_BadQuantityPrecisionOrRange_IsRejected(double quantity)
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, (decimal)quantity));

        Assert.Equal("INVALID_QUANTITY", result.ErrorCode);
    }

    [Fact]
    public async Task Register_LongComment_IsRejected()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, comment: new string('а', 301)));

        Assert.Equal("COMMENT_TOO_LONG", result.ErrorCode);
    }

    [Fact]
    public async Task Register_ParallelSameDocumentId_AppliesOnlyOnce()
    {
        var product = await CreateProductAsync(0, 1000);
        var documentId = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            _service.RegisterAsync(Receipt(product.Id, 5, documentId: documentId))));

        Assert.Single(results, x => x.Success);
        Assert.All(results.Where(x => !x.Success), x => Assert.Equal("DUPLICATE_DOCUMENT", x.ErrorCode));
        Assert.Equal(5, await GetBalanceAsync(product.Id));
    }
}
