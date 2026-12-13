using Microsoft.EntityFrameworkCore;
using Npgsql;
using WarehouseInventory.Data;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.IntegrationTests;

/// <summary>
/// Проверки инициализации на собственной пустой базе (не на общей фикстуре):
/// одновременный старт, повторный запуск, отсутствие демо-данных, первый администратор.
/// </summary>
public class DatabaseInitializerTests : IAsyncLifetime
{
    private readonly DbFactory _factory;

    public DatabaseInitializerTests()
    {
        var server = Environment.GetEnvironmentVariable("WAREHOUSE_TEST_CONNECTION")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=warehouse";
        var connection = DatabaseFixture.BuildIsolatedConnection(server);
        DatabaseFixture.EnsureTestDatabase(connection);
        _factory = new DbFactory(connection);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var db = _factory.Create();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task ParallelInitialization_OfMissingDatabase_Succeeds_AndIsIdempotent()
    {
        // Несколько «клиентов» одновременно обнаруживают, что базы нет
        await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => new DatabaseInitializer(_factory).InitializeAsync(DateTime.UtcNow)));

        await using var db = _factory.Create();
        var warehouses = await db.Warehouses.CountAsync();
        var cells = await db.Cells.CountAsync();
        var categories = await db.Categories.CountAsync();

        // Повторная инициализация ничего не дублирует
        await new DatabaseInitializer(_factory).InitializeAsync(DateTime.UtcNow);

        Assert.Equal(warehouses, await db.Warehouses.CountAsync());
        Assert.Equal(cells, await db.Cells.CountAsync());
        Assert.Equal(categories, await db.Categories.CountAsync());
        Assert.True(warehouses > 0);
    }

    [Fact]
    public async Task DefaultInitialization_DoesNotCreateDemoUsersOrProducts()
    {
        var initializer = new DatabaseInitializer(_factory);

        await initializer.InitializeAsync(DateTime.UtcNow);

        await using var db = _factory.Create();
        Assert.False(await db.Users.AnyAsync());
        Assert.False(await db.Products.AnyAsync());
        Assert.False(await initializer.HasDemoCredentialsAsync());
    }

    [Fact]
    public async Task DemoInitialization_CreatesDemoData_AndIsDetected()
    {
        var initializer = new DatabaseInitializer(_factory);

        await initializer.InitializeAsync(DateTime.UtcNow, seedDemoData: true);
        await initializer.InitializeAsync(DateTime.UtcNow, seedDemoData: true);

        await using var db = _factory.Create();
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(30, await db.Products.CountAsync());
        Assert.True(await initializer.HasDemoCredentialsAsync());
    }

    [Fact]
    public async Task ParallelFirstAdministrator_WithDifferentLogins_CreatesExactlyOne()
    {
        var initializer = new DatabaseInitializer(_factory);
        await initializer.InitializeAsync(DateTime.UtcNow);

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => new DatabaseInitializer(_factory).EnsureFirstAdministratorAsync($"admin{i}", "Str0ngPassw0rd!")));

        Assert.Single(results, x => x);
        await using var db = _factory.Create();
        Assert.Equal(1, await db.Users.CountAsync(x => x.Role == UserRole.Administrator));
    }

    [Fact]
    public async Task FirstAdministrator_WithDemoOrShortPassword_IsRefused()
    {
        var initializer = new DatabaseInitializer(_factory);
        await initializer.InitializeAsync(DateTime.UtcNow);

        await Assert.ThrowsAsync<ArgumentException>(() => initializer.EnsureFirstAdministratorAsync("boss", "Admin123"));
        await Assert.ThrowsAsync<ArgumentException>(() => initializer.EnsureFirstAdministratorAsync("boss", "short"));
    }
}
