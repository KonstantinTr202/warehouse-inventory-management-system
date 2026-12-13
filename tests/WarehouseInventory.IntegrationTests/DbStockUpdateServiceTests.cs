using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

/// <summary>Каждый тест создаёт свой товар и не зависит от остальных тестов и от порядка запуска.</summary>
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

    [Fact]
    public async Task AddStock_ValidRequest_IncreasesBalance_AndStoresUser()
    {
        var product = await _fixture.CreateProductAsync(20);
        var documentId = Guid.NewGuid();

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.Id, _fixture.WarehouseId, 1, documentId, _fixture.SupplierId), _fixture.StorekeeperId, CancellationToken.None);

        Assert.True(result.Success, result.ErrorCode);
        Assert.Equal(21, result.NewBalance);
        Assert.Equal(21, await _fixture.GetBalanceAsync(product.Id));
        Assert.StartsWith("ПР-", result.DocumentNumber);

        await using var db = _fixture.Factory.Create();
        var document = await db.MovementDocuments.SingleAsync(x => x.Id == documentId);
        Assert.Equal(_fixture.StorekeeperId, document.UserId);
        Assert.Equal(_fixture.SupplierId, document.CounterpartyId);
    }

    [Fact]
    public async Task DeductStock_TooMuch_ReturnsInsufficientStock()
    {
        var product = await _fixture.CreateProductAsync(20);

        var result = await _service.DeductStockAsync(
            new DeductStockRequest(product.Id, _fixture.WarehouseId, 100, Guid.NewGuid(), null), null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("INSUFFICIENT_STOCK", result.ErrorCode);
        Assert.Equal(20, result.NewBalance);
    }

    [Fact]
    public async Task DeductStock_WrongCounterpartyKind_IsRejected()
    {
        var product = await _fixture.CreateProductAsync(20);

        var result = await _service.DeductStockAsync(
            new DeductStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid(), null, _fixture.SupplierId), null, CancellationToken.None);

        Assert.Equal("COUNTERPARTY_KIND_MISMATCH", result.ErrorCode);
        Assert.Equal(20, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task AddStock_WrongWarehouse_ReturnsMismatch()
    {
        var product = await _fixture.CreateProductAsync(20);

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.Id, Guid.NewGuid(), 1, Guid.NewGuid()), null, CancellationToken.None);

        Assert.Equal("WAREHOUSE_MISMATCH", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_ProductWithoutCell_ReturnsCellNotAssigned()
    {
        var product = await _fixture.CreateProductAsync(0, withCell: false);

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid()), null, CancellationToken.None);

        Assert.Equal("CELL_NOT_ASSIGNED", result.ErrorCode);
        Assert.Equal(0, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task AddStock_InactiveUser_IsRejected()
    {
        var product = await _fixture.CreateProductAsync(0);

        var result = await _service.AddStockAsync(
            new AddStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid()), _fixture.InactiveUserId, CancellationToken.None);

        Assert.Equal("USER_INACTIVE", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_UnknownProduct_ReturnsNotFound()
    {
        var result = await _service.AddStockAsync(
            new AddStockRequest(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid()), null, CancellationToken.None);

        Assert.Equal("PRODUCT_NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task AddStock_Null_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _service.AddStockAsync(null!, null, CancellationToken.None));
    }

    [Fact]
    public async Task AddStock_Cancelled_Throws()
    {
        var product = await _fixture.CreateProductAsync(0);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.AddStockAsync(
            new AddStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid()), null, source.Token));
    }
}
