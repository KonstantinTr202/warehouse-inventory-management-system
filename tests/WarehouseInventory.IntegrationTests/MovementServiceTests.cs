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

    private Task<Product> CreateProductAsync(decimal quantity, decimal capacity = 100)
        => _fixture.CreateProductAsync(quantity, capacity);

    private Task<decimal> GetBalanceAsync(Guid productId) => _fixture.GetBalanceAsync(productId);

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

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, counterpartyId: _fixture.CustomerId));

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

    // ---- Issue #13: целостность данных ----

    [Fact]
    public async Task Register_MergedLinesAboveMaxQuantity_IsRejected()
    {
        var product = await CreateProductAsync(0, MovementService.MaxQuantity);

        // Каждая строка в пределах лимита, но вместе — больше 999 999 999,999
        var result = await _service.RegisterAsync(new MovementRequest(MovementType.Receipt, null, null, null,
        [
            new MovementLineRequest(product.Id, 600_000_000m),
            new MovementLineRequest(product.Id, 600_000_000m)
        ]));

        Assert.False(result.Success);
        Assert.Equal("INVALID_QUANTITY", result.ErrorCode);
        Assert.Equal(0, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_ManyMaxLinesOfOneProduct_IsRejectedWithoutException()
    {
        var product = await CreateProductAsync(0);
        var lines = Enumerable.Range(0, 1_000)
            .Select(_ => new MovementLineRequest(product.Id, MovementService.MaxQuantity))
            .ToList();

        var result = await _service.RegisterAsync(new MovementRequest(MovementType.Receipt, null, null, null, lines));

        Assert.Equal("INVALID_QUANTITY", result.ErrorCode);
    }

    [Fact]
    public async Task Register_InactiveUser_IsRejected()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, userId: _fixture.InactiveUserId));

        Assert.Equal("USER_INACTIVE", result.ErrorCode);
        Assert.Equal(1, await GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Register_ActiveUser_IsSavedInDocument()
    {
        var product = await CreateProductAsync(1);

        var result = await _service.RegisterAsync(Receipt(product.Id, 1, counterpartyId: _fixture.SupplierId, userId: _fixture.StorekeeperId));

        Assert.True(result.Success, result.Message);
        var document = await _service.GetDocumentAsync(result.DocumentId!.Value);
        Assert.NotNull(document);
        Assert.Equal("Тестовый кладовщик", document.UserName);
        Assert.Equal("Тестовый поставщик", document.CounterpartyName);
    }

    [Fact]
    public async Task Register_ParallelMultiLineDocumentsWithOverlappingProducts_KeepBalancesConsistent()
    {
        var a = await CreateProductAsync(1000, 10_000);
        var b = await CreateProductAsync(1000, 10_000);

        // Половина документов перечисляет товары в порядке A,B, половина — B,A: классический сценарий взаимной блокировки
        var tasks = Enumerable.Range(0, 20).Select(i => _service.RegisterAsync(new MovementRequest(
            MovementType.Shipment, null, null, null,
            i % 2 == 0
                ? [new MovementLineRequest(a.Id, 1), new MovementLineRequest(b.Id, 2)]
                : [new MovementLineRequest(b.Id, 2), new MovementLineRequest(a.Id, 1)])));
        var results = await Task.WhenAll(tasks);

        Assert.All(results, x => Assert.True(x.Success, x.Message));
        Assert.Equal(1000 - 20, await GetBalanceAsync(a.Id));
        Assert.Equal(1000 - 40, await GetBalanceAsync(b.Id));
    }

    // ---- Issue #14: приход без ячейки ----

    [Fact]
    public async Task Register_ReceiptForProductWithoutCell_IsRejected()
    {
        var product = await _fixture.CreateProductAsync(0, withCell: false);

        var result = await _service.RegisterAsync(Receipt(product.Id, 5));

        Assert.False(result.Success);
        Assert.Equal("CELL_NOT_ASSIGNED", result.ErrorCode);
        Assert.Equal(0, await GetBalanceAsync(product.Id));
    }

    // ---- Issue #21: журнал не складывает разные единицы ----

    [Fact]
    public async Task Journal_TotalsAreGroupedByUnit()
    {
        var pieces = await _fixture.CreateProductAsync(0, 1000, "шт");
        var kilos = await _fixture.CreateProductAsync(0, 1000, "кг");

        var result = await _service.RegisterAsync(new MovementRequest(MovementType.Receipt, null, null, null,
            [new MovementLineRequest(pieces.Id, 5), new MovementLineRequest(kilos.Id, 2.5m)]));

        var row = (await _service.GetJournalAsync(MovementType.Receipt, 500)).Single(x => x.Id == result.DocumentId);
        Assert.Equal(2, row.LineCount);
        Assert.Equal(5, row.Totals.Single(x => x.Unit == "шт").Quantity);
        Assert.Equal(2.5m, row.Totals.Single(x => x.Unit == "кг").Quantity);

        var document = await _service.GetDocumentAsync(result.DocumentId!.Value);
        Assert.Equal(2, document!.Lines.Count);
    }
}
