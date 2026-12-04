using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

[Collection("database")]
public class StorageRulesTests
{
    private readonly DatabaseFixture _fixture;
    private readonly CatalogService _catalog;

    public StorageRulesTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
        _catalog = new CatalogService(fixture.Factory);
    }

    private async Task<(Product Product, Cell Cell)> CreateAsync(decimal quantity)
    {
        await using var db = _fixture.Factory.Create();
        var category = await db.Categories.FirstAsync();
        var warehouse = await db.Warehouses.FirstAsync();
        var code = $"S-{Guid.NewGuid().ToString("N")[..6]}";
        var cell = new Cell { WarehouseId = warehouse.Id, Code = code, Capacity = 100 };
        var product = new Product
        {
            Sku = code,
            Name = "Товар хранения",
            CategoryId = category.Id,
            CellId = cell.Id,
            Balance = new StockBalance { Quantity = quantity }
        };
        db.Cells.Add(cell);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return (product, cell);
    }

    private async Task<Cell> CreateCellAsync()
    {
        await using var db = _fixture.Factory.Create();
        var warehouse = await db.Warehouses.FirstAsync();
        var cell = new Cell { WarehouseId = warehouse.Id, Code = $"C-{Guid.NewGuid().ToString("N")[..6]}", Capacity = 50 };
        db.Cells.Add(cell);
        await db.SaveChangesAsync();
        return cell;
    }

    [Fact]
    public async Task ChangeCell_WithPositiveBalance_IsRejected()
    {
        var (product, cell) = await CreateAsync(10);
        var other = await CreateCellAsync();
        product.CellId = other.Id;

        var result = await _catalog.SaveProductAsync(product);

        Assert.False(result.Success);
        await using var db = _fixture.Factory.Create();
        Assert.Equal(cell.Id, (await db.Products.FirstAsync(x => x.Id == product.Id)).CellId);
    }

    [Fact]
    public async Task ChangeCell_WithZeroBalance_IsAllowed()
    {
        var (product, _) = await CreateAsync(0);
        var other = await CreateCellAsync();
        product.CellId = other.Id;

        var result = await _catalog.SaveProductAsync(product);

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public async Task SaveProduct_CellOfAnotherProduct_IsRejected()
    {
        var (first, cell) = await CreateAsync(0);
        var (second, _) = await CreateAsync(0);
        second.CellId = cell.Id;

        var result = await _catalog.SaveProductAsync(second);

        Assert.False(result.Success);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task Database_RejectsTwoProductsInOneCell()
    {
        var (_, cell) = await CreateAsync(0);
        await using var db = _fixture.Factory.Create();
        var category = await db.Categories.FirstAsync();
        db.Products.Add(new Product { Sku = $"D-{Guid.NewGuid().ToString("N")[..6]}", Name = "Дубль", CategoryId = category.Id, CellId = cell.Id });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Database_RejectsNonPositiveCapacity()
    {
        await using var db = _fixture.Factory.Create();
        var warehouse = await db.Warehouses.FirstAsync();
        db.Cells.Add(new Cell { WarehouseId = warehouse.Id, Code = "BAD", Capacity = 0 });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Database_RejectsNegativeMinQuantity()
    {
        await using var db = _fixture.Factory.Create();
        var category = await db.Categories.FirstAsync();
        db.Products.Add(new Product { Sku = $"M-{Guid.NewGuid().ToString("N")[..6]}", Name = "Минус", CategoryId = category.Id, MinQuantity = -1 });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveProduct_WithNewCategory_CreatesBothInOneTransaction()
    {
        var name = $"Категория-{Guid.NewGuid().ToString("N")[..6]}";
        var product = new Product { Sku = $"N-{Guid.NewGuid().ToString("N")[..6]}", Name = "С новой категорией" };

        var result = await _catalog.SaveProductAsync(product, name);

        Assert.True(result.Success, result.Message);
        await using var db = _fixture.Factory.Create();
        Assert.True(await db.Categories.AnyAsync(x => x.Name == name));
    }

    [Fact]
    public async Task SaveProduct_WithNewCategoryAndDuplicateSku_LeavesNoCategory()
    {
        var (existing, _) = await CreateAsync(0);
        var name = $"Категория-{Guid.NewGuid().ToString("N")[..6]}";

        var result = await _catalog.SaveProductAsync(new Product { Sku = existing.Sku, Name = "Дубль артикула" }, name);

        Assert.False(result.Success);
        await using var db = _fixture.Factory.Create();
        Assert.False(await db.Categories.AnyAsync(x => x.Name == name));
    }
}
