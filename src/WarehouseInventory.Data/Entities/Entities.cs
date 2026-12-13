namespace WarehouseInventory.Data.Entities;

public enum UserRole
{
    Administrator = 1,
    Storekeeper = 2
}

public enum MovementType
{
    Receipt = 1,
    Shipment = 2
}

public enum CounterpartyKind
{
    Supplier = 1,
    Customer = 2
}

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Login { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public List<Product> Products { get; set; } = [];
}

public class Warehouse
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public List<Cell> Cells { get; set; } = [];
}

public class Cell
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public string Code { get; set; } = string.Empty;
    public decimal Capacity { get; set; }
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Unit { get; set; } = "шт";
    public decimal MinQuantity { get; set; }
    public Guid? CellId { get; set; }
    public Cell? Cell { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public StockBalance? Balance { get; set; }
}

public class StockBalance
{
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }

    /// <summary>Зарезервировано под будущие отгрузки. Доступно к отгрузке: Quantity − Reserved.</summary>
    public decimal Reserved { get; set; }
}

public class Counterparty
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public CounterpartyKind Kind { get; set; }
    public string Phone { get; set; } = string.Empty;
}

public class MovementDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public MovementType Type { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CounterpartyId { get; set; }
    public Counterparty? Counterparty { get; set; }
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string? Comment { get; set; }

    /// <summary>Документ создан инвентаризацией (корректировка остатка до фактического).</summary>
    public bool IsInventory { get; set; }

    /// <summary>Время отмены проведения; null — документ действует.</summary>
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public string? CancelReason { get; set; }

    public List<MovementLine> Lines { get; set; } = [];
}

public class MovementLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public MovementDocument? Document { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
}
