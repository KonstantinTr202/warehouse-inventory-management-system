using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data;

namespace WarehouseInventory.IntegrationTests;

public class DatabaseFixture : IAsyncLifetime
{
    public DbFactory Factory { get; }
    public string ConnectionString { get; }

    public DatabaseFixture()
    {
        var connection = Environment.GetEnvironmentVariable("WAREHOUSE_TEST_CONNECTION")
            ?? "Host=127.0.0.1;Port=5432;Database=warehouse_tests;Username=postgres;Password=warehouse";
        ConnectionString = connection;
        Factory = new DbFactory(connection);
    }

    public async Task InitializeAsync()
    {
        await using var db = Factory.Create();
        await db.Database.EnsureDeletedAsync();
        await new DatabaseInitializer(Factory).InitializeAsync(DateTime.UtcNow);
    }

    public async Task DisposeAsync()
    {
        await using var db = Factory.Create();
        await db.Database.EnsureDeletedAsync();
    }
}

[CollectionDefinition("database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
