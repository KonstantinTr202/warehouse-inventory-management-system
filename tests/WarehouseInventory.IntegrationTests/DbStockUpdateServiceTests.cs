using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

[Collection("database")]
public class DbStockUpdateServiceTests
{
    private readonly DatabaseFixture _fixture;
    private readonly DbStockUpdateService _service;

    public DbStockUpdateServiceTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
        _service = new DbStockUpdateService(fixture.Factory, new MovementService(fixture.Factory));
    }

    private async Task<(Guid ItemId, Guid WarehouseId, decimal Balance)> FindProductAsync()
    {
        await using var db = _fixture.Factory.Create();
        var row = await db.Products
            .Where(x => x.Balance!.Quantity > 10 && x.Cell != null)
            .Select(x => new { x.Id, x.Cell!.WarehouseId, x.Balance!.Quantity })
            .FirstAsync();
        return (row.Id, row.WarehouseId, row.Quantity);
    }

    [Fact]
    public async Task AddStock_ValidRequest_IncreasesBalance()
    {
        var product = await FindProductAsync();

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.ItemId, product.WarehouseId, 1, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(product.Balance + 1, result.NewBalance);
    }

    [Fact]
    public async Task DeductStock_TooMuch_ReturnsInsufficientStock()
    {
        var product = await FindProductAsync();

        var result = await _service.DeductStockAsync(
            new DeductStockRequest(product.ItemId, product.WarehouseId, 100000, Guid.NewGuid(), null), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("INSUFFICIENT_STOCK", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_WrongWarehouse_ReturnsMismatch()
    {
        var product = await FindProductAsync();

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.ItemId, Guid.NewGuid(), 1, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("WAREHOUSE_MISMATCH", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_UnknownProduct_ReturnsNotFound()
    {
        var result = await _service.AddStockAsync(
            new AddStockRequest(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("PRODUCT_NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_Null_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _service.AddStockAsync(null!, CancellationToken.None));
    }

    [Fact]
    public async Task AddStock_Cancelled_Throws()
    {
        var product = await FindProductAsync();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.AddStockAsync(
            new AddStockRequest(product.ItemId, product.WarehouseId, 1, Guid.NewGuid()), source.Token));
    }
}
