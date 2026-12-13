using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

/// <summary>
/// Реализация внешнего контракта поверх <see cref="MovementService"/>: WPF-клиент и HTTP API
/// проводят документы одним и тем же кодом, поэтому правила (ячейка, вместимость, остаток) совпадают.
/// </summary>
public class DbStockUpdateService : IStockUpdateService
{
    private readonly DbFactory _factory;
    private readonly MovementService _movements;

    public DbStockUpdateService(DbFactory factory, MovementService movements)
    {
        _factory = factory;
        _movements = movements;
    }

    public Task<StockUpdateResult> AddStockAsync(AddStockRequest request, Guid? userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ApplyAsync(MovementType.Receipt, request.ItemId, request.WarehouseId, request.Quantity,
            request.MovementDocumentId, request.CounterpartyId, userId, request.Comment, cancellationToken);
    }

    public Task<StockUpdateResult> DeductStockAsync(DeductStockRequest request, Guid? userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ApplyAsync(MovementType.Shipment, request.ItemId, request.WarehouseId, request.Quantity,
            request.MovementDocumentId, request.CounterpartyId, userId, request.Comment, cancellationToken);
    }

    private async Task<StockUpdateResult> ApplyAsync(
        MovementType type,
        Guid itemId,
        Guid warehouseId,
        decimal quantity,
        Guid documentId,
        Guid? counterpartyId,
        Guid? userId,
        string? comment,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (documentId == Guid.Empty)
        {
            return new StockUpdateResult(false, await GetBalanceAsync(itemId, cancellationToken), "INVALID_DOCUMENT_ID");
        }

        if (!MovementService.IsValidQuantity(quantity))
        {
            return new StockUpdateResult(false, await GetBalanceAsync(itemId, cancellationToken), "INVALID_QUANTITY");
        }

        await using (var db = _factory.Create())
        {
            var product = await db.Products.AsNoTracking()
                .Where(x => x.Id == itemId)
                .Select(x => new { WarehouseId = x.Cell != null ? (Guid?)x.Cell.WarehouseId : null })
                .FirstOrDefaultAsync(cancellationToken);
            if (product is null)
            {
                return new StockUpdateResult(false, 0, "PRODUCT_NOT_FOUND");
            }

            if (product.WarehouseId is null)
            {
                return new StockUpdateResult(false, await GetBalanceAsync(itemId, cancellationToken), "CELL_NOT_ASSIGNED");
            }

            if (product.WarehouseId != warehouseId)
            {
                return new StockUpdateResult(false, await GetBalanceAsync(itemId, cancellationToken), "WAREHOUSE_MISMATCH");
            }
        }

        var result = await _movements.RegisterAsync(
            new MovementRequest(type, counterpartyId, userId, comment, [new MovementLineRequest(itemId, quantity)], documentId),
            cancellationToken);

        // При успехе остаток берём из той же транзакции, что и проведение документа
        var balance = result.Balances is not null && result.Balances.TryGetValue(itemId, out var value)
            ? value
            : await GetBalanceAsync(itemId, cancellationToken);
        return new StockUpdateResult(result.Success, balance, result.ErrorCode, result.Number);
    }

    private async Task<decimal> GetBalanceAsync(Guid itemId, CancellationToken cancellationToken)
    {
        await using var db = _factory.Create();
        return await db.StockBalances.AsNoTracking()
            .Where(x => x.ProductId == itemId)
            .Select(x => x.Quantity)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
