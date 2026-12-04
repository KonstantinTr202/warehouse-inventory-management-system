using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public record ProductRow(
    Guid Id,
    string Sku,
    string Name,
    Guid CategoryId,
    string CategoryName,
    string Unit,
    decimal MinQuantity,
    Guid? CellId,
    string CellCode,
    string Barcode,
    decimal Quantity,
    decimal Capacity,
    StockStatus Status);

public record CellInfo(
    Guid Id,
    string Code,
    decimal Capacity,
    Guid? ProductId,
    string ProductName,
    string Unit,
    decimal Quantity,
    decimal MinQuantity,
    StockStatus Status);

public record JournalRow(
    Guid Id,
    string Number,
    MovementType Type,
    DateTime CreatedAt,
    string CounterpartyName,
    string UserName,
    string Summary,
    decimal TotalQuantity);

public record MovementLineRequest(Guid ProductId, decimal Quantity);

public record MovementRequest(
    MovementType Type,
    Guid? CounterpartyId,
    Guid? UserId,
    string? Comment,
    IReadOnlyList<MovementLineRequest> Lines,
    Guid? DocumentId = null);

public record MovementResult(bool Success, string? ErrorCode, string Message, Guid? DocumentId = null, string? Number = null, IReadOnlyDictionary<Guid, decimal>? Balances = null);

public record TurnoverRow(
    string Sku,
    string Name,
    string Unit,
    decimal Receipts,
    decimal Shipments,
    decimal Balance,
    decimal Opening = 0m);

public record UnitTotal(string Unit, decimal Receipts, decimal Shipments);

public record DocumentLineRow(string Sku, string Name, string Unit, decimal Quantity);

public record DailyPoint(DateTime Day, decimal Receipts, decimal Shipments);

public record OperationResult(bool Success, string Message);
