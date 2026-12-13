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
    StockStatus Status,
    decimal Reserved = 0m)
{
    /// <summary>Доступно к отгрузке с учётом резерва.</summary>
    public decimal Available => Quantity - Reserved;
}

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
    int LineCount,
    IReadOnlyList<UnitQuantity> Totals,
    bool IsCancelled = false,
    bool IsInventory = false)
{
    /// <summary>Итог по документу с разбивкой по единицам измерения, например «5 шт; 2,5 кг».</summary>
    public string TotalText => string.Join("; ", Totals.Select(x => $"{x.Quantity:0.###} {x.Unit}"));
}

public record UnitQuantity(string Unit, decimal Quantity);

public record MovementLineRequest(Guid ProductId, decimal Quantity);

public record MovementRequest(
    MovementType Type,
    Guid? CounterpartyId,
    Guid? UserId,
    string? Comment,
    IReadOnlyList<MovementLineRequest> Lines,
    Guid? DocumentId = null,
    bool IsInventory = false);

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

public record DocumentDetails(
    Guid Id,
    string Number,
    MovementType Type,
    DateTime CreatedAt,
    string UserName,
    string CounterpartyName,
    string Comment,
    IReadOnlyList<DocumentLineRow> Lines,
    bool IsInventory = false,
    DateTime? CancelledAt = null,
    string CancelReason = "");

/// <summary>Точка графика: количество за день в одной единице измерения.</summary>
public record DailyPoint(DateTime Day, decimal Receipts, decimal Shipments, string Unit = "");

public record OperationResult(bool Success, string Message);
