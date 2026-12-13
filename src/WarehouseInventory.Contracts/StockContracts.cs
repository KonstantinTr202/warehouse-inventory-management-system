namespace WarehouseInventory.Contracts;

/// <summary>Приход товара через внешнее API.</summary>
/// <param name="CounterpartyId">Необязательный поставщик. Если указан, должен существовать и иметь тип «поставщик».</param>
/// <param name="Comment">Необязательный комментарий к документу, до 300 символов.</param>
public record AddStockRequest(
    Guid ItemId,
    Guid WarehouseId,
    decimal Quantity,
    Guid MovementDocumentId,
    Guid? CounterpartyId = null,
    string? Comment = null
);

/// <summary>Отгрузка товара через внешнее API.</summary>
/// <param name="CounterpartyId">Необязательный получатель. Если указан, должен существовать и иметь тип «получатель».</param>
public record DeductStockRequest(
    Guid ItemId,
    Guid WarehouseId,
    decimal Quantity,
    Guid MovementDocumentId,
    string? Comment,
    Guid? CounterpartyId = null
);

public record StockUpdateResult(
    bool Success,
    decimal NewBalance,
    string? ErrorCode,
    string? DocumentNumber = null
);

/// <summary>
/// Внутренний контракт между слоем API и слоем данных.
/// <paramref name="userId"/> — идентификатор аутентифицированного пользователя из JWT: он сохраняется в складском документе.
/// </summary>
public interface IStockUpdateService
{
    Task<StockUpdateResult> AddStockAsync(AddStockRequest request, Guid? userId, CancellationToken cancellationToken);
    Task<StockUpdateResult> DeductStockAsync(DeductStockRequest request, Guid? userId, CancellationToken cancellationToken);
}
