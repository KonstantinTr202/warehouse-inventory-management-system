using Microsoft.EntityFrameworkCore;
using Npgsql;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class CatalogService
{
    private readonly DbFactory _factory;

    public CatalogService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<List<ProductRow>> GetProductsAsync(string? search = null, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLower();
            query = query.Where(x => x.Name.ToLower().Contains(text) || x.Sku.ToLower().Contains(text));
        }

        var items = await query
            .OrderBy(x => x.Sku)
            .Select(x => new
            {
                x.Id,
                x.Sku,
                x.Name,
                x.CategoryId,
                CategoryName = x.Category!.Name,
                x.Unit,
                x.MinQuantity,
                x.CellId,
                CellCode = x.Cell != null ? x.Cell.Code : string.Empty,
                x.Barcode,
                Quantity = x.Balance != null ? x.Balance.Quantity : 0m,
                Reserved = x.Balance != null ? x.Balance.Reserved : 0m,
                Capacity = x.Cell != null ? x.Cell.Capacity : 0m
            })
            .ToListAsync(cancellationToken);

        return items
            .Select(x => new ProductRow(
                x.Id, x.Sku, x.Name, x.CategoryId, x.CategoryName, x.Unit, x.MinQuantity, x.CellId, x.CellCode,
                x.Barcode, x.Quantity, x.Capacity, StockRules.GetStatus(x.Quantity, x.MinQuantity, x.Capacity), x.Reserved))
            .ToList();
    }

    public async Task<List<Category>> GetCategoriesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        return await db.Categories.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }

    public async Task<OperationResult> SaveCategoryAsync(string name, CancellationToken cancellationToken = default)
    {
        var value = name.Trim();
        if (value.Length == 0)
        {
            return new OperationResult(false, "Введите название категории");
        }

        await using var db = _factory.Create();
        if (await db.Categories.AnyAsync(x => x.Name == value, cancellationToken))
        {
            return new OperationResult(false, "Такая категория уже есть");
        }

        db.Categories.Add(new Category { Name = value });
        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Категория добавлена");
    }

    public async Task<OperationResult> SaveProductAsync(Product product, CancellationToken cancellationToken = default)
        => await SaveProductAsync(product, null, cancellationToken);

    /// <summary>Сохраняет товар; новая категория создаётся в той же транзакции, что и товар.</summary>
    public async Task<OperationResult> SaveProductAsync(Product product, string? newCategoryName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(product.Sku) || string.IsNullOrWhiteSpace(product.Name))
        {
            return new OperationResult(false, "Заполните артикул и название");
        }

        var newCategory = newCategoryName?.Trim();
        if (product.CategoryId == Guid.Empty && string.IsNullOrEmpty(newCategory))
        {
            return new OperationResult(false, "Выберите категорию");
        }

        if (!string.IsNullOrWhiteSpace(product.Barcode) && !Ean13.IsValid(product.Barcode.Trim()))
        {
            return new OperationResult(false, "Штрихкод должен быть корректным EAN-13 из 13 цифр");
        }

        if (product.MinQuantity < 0)
        {
            return new OperationResult(false, "Минимальный остаток не может быть отрицательным");
        }

        product.Sku = product.Sku.Trim().ToUpper();
        product.Name = product.Name.Trim();
        product.Barcode = product.Barcode.Trim();

        await using var db = _factory.Create();
        // Транзакция и блокировка строки товара: смена ячейки не должна пересечься с одновременным приходом
        // (MovementService блокирует ту же строку FOR UPDATE на время проведения документа).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await MovementService.LockProductsAsync(db, [product.Id], cancellationToken);

        if (!string.IsNullOrEmpty(newCategory))
        {
            var category = await db.Categories.FirstOrDefaultAsync(x => x.Name == newCategory, cancellationToken);
            if (category is null)
            {
                category = new Category { Name = newCategory };
                db.Categories.Add(category);
            }

            product.CategoryId = category.Id;
        }

        // Артикул уникален без учёта регистра: «t-01» и «T-01» — один и тот же товар
        if (await db.Products.AnyAsync(x => x.Sku.ToUpper() == product.Sku && x.Id != product.Id, cancellationToken))
        {
            return new OperationResult(false, "Товар с таким артикулом уже есть");
        }

        if (product.CellId is not null
            && await db.Products.AnyAsync(x => x.CellId == product.CellId && x.Id != product.Id, cancellationToken))
        {
            return new OperationResult(false, "Эта ячейка уже занята другим товаром");
        }

        if (product.CellId is { } cellId && !await db.Cells.AnyAsync(x => x.Id == cellId, cancellationToken))
        {
            return new OperationResult(false, "Выбранная ячейка не найдена");
        }

        var existing = await db.Products.Include(x => x.Balance).FirstOrDefaultAsync(x => x.Id == product.Id, cancellationToken);
        if (existing is not null && existing.CellId != product.CellId)
        {
            // Остаток привязан к ячейке: переносить товар можно только пустым, иначе нужна операция движения
            var balance = existing.Balance?.Quantity ?? 0m;
            if (balance > 0)
            {
                return new OperationResult(false, "Нельзя сменить ячейку: на остатке есть товар. Сначала отгрузите его");
            }
        }

        if (existing is null)
        {
            db.Products.Add(new Product
            {
                Id = product.Id,
                Sku = product.Sku,
                Name = product.Name,
                CategoryId = product.CategoryId,
                Unit = product.Unit,
                MinQuantity = product.MinQuantity,
                CellId = product.CellId,
                Barcode = product.Barcode,
                Balance = new StockBalance { Quantity = 0 }
            });
        }
        else
        {
            existing.Sku = product.Sku;
            existing.Name = product.Name;
            existing.CategoryId = product.CategoryId;
            existing.Unit = product.Unit;
            existing.MinQuantity = product.MinQuantity;
            existing.CellId = product.CellId;
            existing.Barcode = product.Barcode;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            return new OperationResult(false, pg.ConstraintName switch
            {
                "IX_Products_CellId" => "Эта ячейка уже занята другим товаром",
                "IX_Products_Sku" => "Товар с таким артикулом уже есть",
                _ => "Такая запись уже существует"
            });
        }

        return new OperationResult(true, "Товар сохранён");
    }

    public async Task<OperationResult> DeleteProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        if (await db.MovementLines.AnyAsync(x => x.ProductId == id, cancellationToken))
        {
            return new OperationResult(false, "Товар нельзя удалить: по нему есть движения");
        }

        var product = await db.Products.Include(x => x.Balance).FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (product is null)
        {
            return new OperationResult(false, "Товар не найден");
        }

        if (product.Balance is not null)
        {
            db.StockBalances.Remove(product.Balance);
        }

        db.Products.Remove(product);
        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Товар удалён");
    }
}
