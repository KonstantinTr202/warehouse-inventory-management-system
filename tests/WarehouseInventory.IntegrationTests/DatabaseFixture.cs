using Microsoft.EntityFrameworkCore;
using Npgsql;
using WarehouseInventory.Data;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.IntegrationTests;

/// <summary>
/// Изолированная тестовая база: для каждого запуска создаётся новая БД с уникальным именем
/// <c>warehouse_tests_&lt;случайный суффикс&gt;</c>. Удаляется только та база, которую создала эта фикстура.
/// Строку подключения к серверу можно задать переменной WAREHOUSE_TEST_CONNECTION; имя базы в ней игнорируется.
/// </summary>
public class DatabaseFixture : IAsyncLifetime
{
    public const string AdminLogin = "test_admin";
    public const string AdminPassword = "TestAdmin#2026";
    public const string StorekeeperLogin = "test_store";
    public const string StorekeeperPassword = "TestStore#2026";
    public const string InactiveLogin = "test_inactive";
    public const string InactivePassword = "TestInactive#2026";

    private bool _created;

    public DbFactory Factory { get; }
    public string ConnectionString { get; }

    public Guid AdminId { get; private set; }
    public Guid StorekeeperId { get; private set; }
    public Guid InactiveUserId { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid WarehouseId { get; private set; }

    public DatabaseFixture()
    {
        var server = Environment.GetEnvironmentVariable("WAREHOUSE_TEST_CONNECTION")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=warehouse";
        ConnectionString = BuildIsolatedConnection(server);
        EnsureTestDatabase(ConnectionString);
        Factory = new DbFactory(ConnectionString);
    }

    /// <summary>Подставляет в строку подключения уникальное имя тестовой базы.</summary>
    public static string BuildIsolatedConnection(string server)
    {
        var builder = new NpgsqlConnectionStringBuilder(server)
        {
            Database = $"warehouse_tests_{Guid.NewGuid():N}"[..32]
        };
        return builder.ConnectionString;
    }

    // Фикстура удаляет базу целиком: работаем только с БД, имя которой начинается с warehouse_tests_
    public static void EnsureTestDatabase(string connection)
    {
        var name = new NpgsqlConnectionStringBuilder(connection).Database;
        if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("warehouse_tests_", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Интеграционные тесты удаляют базу данных. Имя базы должно начинаться с warehouse_tests_, получено: '{name}'");
        }
    }

    public async Task InitializeAsync()
    {
        await using (var db = Factory.Create())
        {
            if (await db.Database.CanConnectAsync())
            {
                // Совпадение случайного имени практически невозможно, но чужую базу не трогаем никогда
                throw new InvalidOperationException("Тестовая база с таким именем уже существует, запуск прерван");
            }
        }

        await new DatabaseInitializer(Factory).InitializeAsync(DateTime.UtcNow, seedDemoData: false);
        _created = true;
        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        if (!_created)
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        await using var db = Factory.Create();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>Свои пользователи и контрагенты: тесты не зависят от демонстрационных данных.</summary>
    private async Task SeedTestDataAsync()
    {
        await using var db = Factory.Create();
        var admin = new User { Login = AdminLogin, PasswordHash = PasswordHasher.Hash(AdminPassword), FullName = "Тестовый администратор", Role = UserRole.Administrator };
        var store = new User { Login = StorekeeperLogin, PasswordHash = PasswordHasher.Hash(StorekeeperPassword), FullName = "Тестовый кладовщик", Role = UserRole.Storekeeper };
        var inactive = new User { Login = InactiveLogin, PasswordHash = PasswordHasher.Hash(InactivePassword), FullName = "Уволенный кладовщик", Role = UserRole.Storekeeper, IsActive = false };
        var supplier = new Counterparty { Name = "Тестовый поставщик", Kind = CounterpartyKind.Supplier };
        var customer = new Counterparty { Name = "Тестовый получатель", Kind = CounterpartyKind.Customer };
        db.Users.AddRange(admin, store, inactive);
        db.Counterparties.AddRange(supplier, customer);
        await db.SaveChangesAsync();

        AdminId = admin.Id;
        StorekeeperId = store.Id;
        InactiveUserId = inactive.Id;
        SupplierId = supplier.Id;
        CustomerId = customer.Id;
        CategoryId = await db.Categories.OrderBy(x => x.Name).Select(x => x.Id).FirstAsync();
        WarehouseId = await db.Warehouses.OrderBy(x => x.Name).Select(x => x.Id).FirstAsync();
    }

    /// <summary>Создаёт отдельный товар со своей ячейкой: каждый тест работает со своими данными.</summary>
    public async Task<Product> CreateProductAsync(decimal quantity, decimal capacity = 100, string unit = "шт", bool withCell = true, string name = "Тестовый товар")
    {
        await using var db = Factory.Create();
        var code = $"T-{Guid.NewGuid().ToString("N")[..8]}";
        Cell? cell = null;
        if (withCell)
        {
            cell = new Cell { WarehouseId = WarehouseId, Code = code[..10], Capacity = capacity };
            db.Cells.Add(cell);
        }

        var product = new Product
        {
            Sku = code,
            Name = name,
            CategoryId = CategoryId,
            CellId = cell?.Id,
            Unit = unit,
            MinQuantity = 5,
            Balance = new StockBalance { Quantity = quantity }
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    public async Task<decimal> GetBalanceAsync(Guid productId)
    {
        await using var db = Factory.Create();
        return await db.StockBalances.Where(x => x.ProductId == productId).Select(x => x.Quantity).FirstAsync();
    }
}

[CollectionDefinition("database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
