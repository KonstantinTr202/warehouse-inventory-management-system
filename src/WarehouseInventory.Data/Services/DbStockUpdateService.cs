using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class DbStockUpdateService : IStockUpdateService
{
    private readonly DbFactory _factory;
    private readonly MovementService _movements;

    public DbStockUpdateService(DbFactory factory, MovementService movements)
    {
        _factory = factory;
        _movements = movements;
    }

    public Task<StockUpdateResult> AddStockAsync(AddStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ApplyAsync(MovementType.Receipt, request.ItemId, request.WarehouseId, request.Quantity, request.MovementDocumentId, null, cancellationToken);
    }

    public Task<StockUpdateResult> DeductStockAsync(DeductStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ApplyAsync(MovementType.Shipment, request.ItemId, request.WarehouseId, request.Quantity, request.MovementDocumentId, request.Comment, cancellationToken);
    }

    private async Task<StockUpdateResult> ApplyAsync(
        MovementType type,
        Guid itemId,
        Guid warehouseId,
        decimal quantity,
        Guid documentId,
        string? comment,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (quantity <= 0)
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

            if (product.WarehouseId != warehouseId)
            {
                return new StockUpdateResult(false, await GetBalanceAsync(itemId, cancellationToken), "WAREHOUSE_MISMATCH");
            }
        }

        var result = await _movements.RegisterAsync(
            new MovementRequest(type, null, null, comment, [new MovementLineRequest(itemId, quantity)], documentId),
            cancellationToken);

        // При успехе остаток берём из той же транзакции, что и проведение документа
        var balance = result.Balances is not null && result.Balances.TryGetValue(itemId, out var value)
            ? value
            : await GetBalanceAsync(itemId, cancellationToken);
        return new StockUpdateResult(result.Success, balance, result.ErrorCode);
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
