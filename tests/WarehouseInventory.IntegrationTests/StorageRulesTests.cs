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
        var category = await db.Categories.FirstAsync(x => x.Id == _fixture.CategoryId);
        var warehouse = await db.Warehouses.FirstAsync(x => x.Id == _fixture.WarehouseId);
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
        var warehouse = await db.Warehouses.FirstAsync(x => x.Id == _fixture.WarehouseId);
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

    [Fact]
    public async Task ChangeCell_ConcurrentWithReceipt_NeverLeavesStockOutsideMap()
    {
        // Повторяем несколько раз: гонка «смена ячейки пустого товара» против «прихода на этот товар»
        for (var i = 0; i < 10; i++)
        {
            var (product, _) = await CreateAsync(0);
            var other = await CreateCellAsync();
            var movements = new MovementService(_fixture.Factory);
            var move = new Product
            {
                Id = product.Id, Sku = product.Sku, Name = product.Name, CategoryId = product.CategoryId,
                Unit = product.Unit, CellId = other.Id, Barcode = string.Empty
            };

            var receipt = movements.RegisterAsync(new MovementRequest(MovementType.Receipt, null, null, null,
                [new MovementLineRequest(product.Id, 5)]));
            var change = _catalog.SaveProductAsync(move);
            await Task.WhenAll(receipt, change);
            var changeResult = await change;

            await using var db = _fixture.Factory.Create();
            var state = await db.Products.Where(x => x.Id == product.Id)
                .Select(x => new { x.CellId, Quantity = x.Balance!.Quantity }).FirstAsync();
            Assert.NotNull(state.CellId);
            // Либо ячейка сменилась до прихода (товар приехал в новую ячейку),
            // либо приход прошёл первым и смена ячейки отклонена — но остаток всегда в той ячейке, что на карте
            if (changeResult.Success)
            {
                Assert.Equal(other.Id, state.CellId);
            }
            else
            {
                Assert.Equal(5, state.Quantity);
            }
        }
    }

    [Fact]
    public async Task UpdateCellCapacity_BelowCurrentStock_IsRejected()
    {
        var (_, cell) = await CreateAsync(40);
        var warehouses = new WarehouseService(_fixture.Factory);

        var tooSmall = await warehouses.UpdateCellCapacityAsync(cell.Id, 30);
        var ok = await warehouses.UpdateCellCapacityAsync(cell.Id, 40);

        Assert.False(tooSmall.Success);
        Assert.True(ok.Success, ok.Message);
    }

    [Fact]
    public async Task DeleteCell_Occupied_IsRejected_Free_IsDeleted()
    {
        var (_, occupied) = await CreateAsync(0);
        var free = await CreateCellAsync();
        var warehouses = new WarehouseService(_fixture.Factory);

        Assert.False((await warehouses.DeleteCellAsync(occupied.Id)).Success);
        Assert.True((await warehouses.DeleteCellAsync(free.Id)).Success);
    }
}
