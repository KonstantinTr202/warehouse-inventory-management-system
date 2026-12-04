using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class WarehouseService
{
    private readonly DbFactory _factory;

    public WarehouseService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<List<Warehouse>> GetWarehousesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        return await db.Warehouses.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }

    public async Task<List<Cell>> GetFreeCellsAsync(Guid? includeCellId, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var busy = db.Products.Where(x => x.CellId != null && x.CellId != includeCellId).Select(x => x.CellId);
        return await db.Cells.AsNoTracking()
            .Include(x => x.Warehouse)
            .Where(x => !busy.Contains(x.Id))
            .OrderBy(x => x.Warehouse!.Name).ThenBy(x => x.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<CellInfo>> GetMapAsync(Guid warehouseId, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var rows = await db.Cells.AsNoTracking()
            .Where(x => x.WarehouseId == warehouseId)
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Capacity,
                Product = db.Products.Where(p => p.CellId == x.Id)
                    .Select(p => new { p.Id, p.Name, p.Unit, p.MinQuantity, Quantity = p.Balance != null ? p.Balance.Quantity : 0m })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => new CellInfo(
            x.Id,
            x.Code,
            x.Capacity,
            x.Product?.Id,
            x.Product?.Name ?? string.Empty,
            x.Product?.Unit ?? string.Empty,
            x.Product?.Quantity ?? 0m,
            x.Product?.MinQuantity ?? 0m,
            StockRules.GetStatus(x.Product?.Quantity ?? 0m, x.Product?.MinQuantity ?? 0m, x.Capacity))).ToList();
    }

    public async Task<OperationResult> SaveWarehouseAsync(Warehouse warehouse, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(warehouse.Name))
        {
            return new OperationResult(false, "Введите название склада");
        }

        await using var db = _factory.Create();
        var existing = await db.Warehouses.FirstOrDefaultAsync(x => x.Id == warehouse.Id, cancellationToken);
        if (existing is null)
        {
            db.Warehouses.Add(new Warehouse { Id = warehouse.Id, Name = warehouse.Name.Trim(), Address = warehouse.Address.Trim() });
        }
        else
        {
            existing.Name = warehouse.Name.Trim();
            existing.Address = warehouse.Address.Trim();
        }

        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Склад сохранён");
    }

    public async Task<OperationResult> AddCellAsync(Guid warehouseId, string code, decimal capacity, CancellationToken cancellationToken = default)
    {
        var value = code.Trim().ToUpper();
        if (value.Length == 0 || capacity <= 0)
        {
            return new OperationResult(false, "Укажите код ячейки и вместимость больше нуля");
        }

        if (value.Length > 10 || capacity > MovementService.MaxQuantity || decimal.Round(capacity, 3) != capacity)
        {
            return new OperationResult(false, "Код ячейки до 10 символов, вместимость — не более 3 знаков после запятой");
        }

        await using var db = _factory.Create();
        if (await db.Cells.AnyAsync(x => x.WarehouseId == warehouseId && x.Code == value, cancellationToken))
        {
            return new OperationResult(false, "Ячейка с таким кодом уже есть");
        }

        db.Cells.Add(new Cell { WarehouseId = warehouseId, Code = value, Capacity = capacity });
        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Ячейка добавлена");
    }
}
