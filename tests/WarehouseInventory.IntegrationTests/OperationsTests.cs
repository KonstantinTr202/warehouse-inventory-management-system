using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

/// <summary>Отмена проведения, инвентаризация и резервирование.</summary>
[Collection("database")]
public class OperationsTests
{
    private readonly DatabaseFixture _fixture;
    private readonly MovementService _service;

    public OperationsTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
        _service = new MovementService(fixture.Factory);
    }

    private Task<MovementResult> RegisterAsync(MovementType type, Guid productId, decimal quantity)
        => _service.RegisterAsync(new MovementRequest(type, null, null, null, [new MovementLineRequest(productId, quantity)]));

    [Fact]
    public async Task CancelReceipt_RestoresBalance_AndExcludesFromReport()
    {
        var product = await _fixture.CreateProductAsync(10);
        var receipt = await RegisterAsync(MovementType.Receipt, product.Id, 5);

        var result = await _service.CancelAsync(receipt.DocumentId!.Value, _fixture.AdminId, "ошибка ввода");

        Assert.True(result.Success, result.Message);
        Assert.Equal(10, await _fixture.GetBalanceAsync(product.Id));
        var today = DateTime.UtcNow.Date;
        var row = (await new ReportService(_fixture.Factory).GetTurnoverAsync(today, today)).Single(x => x.Sku == product.Sku);
        Assert.Equal(0, row.Receipts);
        Assert.Equal(10, row.Opening);
        Assert.Equal(10, row.Balance);
        var document = await _service.GetDocumentAsync(receipt.DocumentId.Value);
        Assert.NotNull(document!.CancelledAt);
        Assert.Equal("ошибка ввода", document.CancelReason);
    }

    [Fact]
    public async Task CancelShipment_ReturnsStock()
    {
        var product = await _fixture.CreateProductAsync(10);
        var shipment = await RegisterAsync(MovementType.Shipment, product.Id, 4);

        var result = await _service.CancelAsync(shipment.DocumentId!.Value, null, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal(10, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task CancelReceipt_AfterGoodsShipped_IsRejected()
    {
        var product = await _fixture.CreateProductAsync(0);
        var receipt = await RegisterAsync(MovementType.Receipt, product.Id, 5);
        await RegisterAsync(MovementType.Shipment, product.Id, 3);

        var result = await _service.CancelAsync(receipt.DocumentId!.Value, null, null);

        Assert.Equal("INSUFFICIENT_STOCK", result.ErrorCode);
        Assert.Equal(2, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task CancelTwice_SecondIsRejected_AndParallelCancelAppliesOnce()
    {
        var product = await _fixture.CreateProductAsync(10);
        var receipt = await RegisterAsync(MovementType.Receipt, product.Id, 5);

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => _service.CancelAsync(receipt.DocumentId!.Value, null, null)));

        Assert.Single(results, x => x.Success);
        Assert.Equal(10, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Inventory_Surplus_CreatesReceiptAdjustment()
    {
        var product = await _fixture.CreateProductAsync(10);

        var result = await _service.RegisterInventoryAsync(product.Id, 13, _fixture.StorekeeperId, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal(13, await _fixture.GetBalanceAsync(product.Id));
        await using var db = _fixture.Factory.Create();
        var document = await db.MovementDocuments.Include(x => x.Lines).SingleAsync(x => x.Id == result.DocumentId);
        Assert.True(document.IsInventory);
        Assert.Equal(MovementType.Receipt, document.Type);
        Assert.Equal(3, Assert.Single(document.Lines).Quantity);
    }

    [Fact]
    public async Task Inventory_Shortage_CreatesShipmentAdjustment_AndNoDifferenceCreatesNothing()
    {
        var product = await _fixture.CreateProductAsync(10);

        var shortage = await _service.RegisterInventoryAsync(product.Id, 6, null, "пересчёт");
        var same = await _service.RegisterInventoryAsync(product.Id, 6, null, null);

        Assert.True(shortage.Success, shortage.Message);
        Assert.StartsWith("РС-", shortage.Number);
        Assert.True(same.Success);
        Assert.Null(same.DocumentId);
        Assert.Equal(6, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Reservation_BlocksShipmentOfReservedStock_UntilReleased()
    {
        var product = await _fixture.CreateProductAsync(10);

        Assert.True((await _service.ReserveAsync(product.Id, 8)).Success);
        var blocked = await RegisterAsync(MovementType.Shipment, product.Id, 5);
        Assert.Equal("INSUFFICIENT_STOCK", blocked.ErrorCode);
        Assert.True((await RegisterAsync(MovementType.Shipment, product.Id, 2)).Success);

        Assert.False((await _service.ReserveAsync(product.Id, 1)).Success);
        Assert.True((await _service.ReleaseReservationAsync(product.Id, 8)).Success);
        Assert.True((await RegisterAsync(MovementType.Shipment, product.Id, 5)).Success);
        Assert.Equal(3, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Inventory_BelowReserved_IsRejected()
    {
        var product = await _fixture.CreateProductAsync(10);
        await _service.ReserveAsync(product.Id, 7);

        var result = await _service.RegisterInventoryAsync(product.Id, 5, null, null);

        Assert.Equal("RESERVED_EXCEEDS_ACTUAL", result.ErrorCode);
        Assert.Equal(10, await _fixture.GetBalanceAsync(product.Id));
    }
}
