using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Data;

public class DatabaseInitializer
{
    private readonly DbFactory _factory;

    public DatabaseInitializer(DbFactory factory)
    {
        _factory = factory;
    }

    private const long LockKey = 7_302_001;

    public async Task InitializeAsync(DateTime today, bool seedDemoData = true, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            // Общая блокировка: WPF-клиент и API могут стартовать одновременно
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_lock({LockKey})", cancellationToken);
            try
            {
                await MigrateAsync(db, cancellationToken);
                if (seedDemoData)
                {
                    await SeedDemoAsync(db, today, cancellationToken);
                }
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>Создаёт первого администратора, только если в базе ещё нет ни одного.</summary>
    public async Task<bool> EnsureFirstAdministratorAsync(string login, string password, string fullName = "Администратор", CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        if (await db.Users.AnyAsync(x => x.Role == UserRole.Administrator, cancellationToken))
        {
            return false;
        }

        db.Users.Add(new User
        {
            Login = login.Trim(),
            PasswordHash = PasswordHasher.Hash(password),
            FullName = fullName,
            Role = UserRole.Administrator
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Параллельный старт уже создал пользователя с таким логином
            return false;
        }

        return true;
    }

    private static async Task MigrateAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        // База могла быть создана раньше через EnsureCreated: схема есть, истории миграций нет
        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Any();
        if (!applied && await TableExistsAsync(db, "Users", cancellationToken))
        {
            var initial = db.Database.GetMigrations().First();
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" varchar(150) NOT NULL PRIMARY KEY, \"ProductVersion\" varchar(32) NOT NULL)",
                cancellationToken);
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
                [initial, "10.0.0"],
                cancellationToken);
        }

        await db.Database.MigrateAsync(cancellationToken);
    }

    private static async Task<bool> TableExistsAsync(AppDbContext db, string table, CancellationToken cancellationToken)
    {
        var exists = await db.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = {table}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        return exists;
    }

    private static async Task SeedDemoAsync(AppDbContext db, DateTime today, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        // Все демо-данные добавляются одной транзакцией: либо всё, либо ничего
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var users = CreateUsers();
        var categories = CreateCategories();
        var warehouses = CreateWarehouses();
        var counterparties = CreateCounterparties();
        var products = CreateProducts(categories, warehouses);

        db.Users.AddRange(users);
        db.Categories.AddRange(categories.Values);
        db.Warehouses.AddRange(warehouses);
        db.Counterparties.AddRange(counterparties);
        db.Products.AddRange(products);
        await db.SaveChangesAsync(cancellationToken);

        var documents = CreateHistory(products, counterparties, users[1], today);
        db.MovementDocuments.AddRange(documents);
        await db.SaveChangesAsync(cancellationToken);

        // Исторические документы получили номера явно: двигаем sequence дальше
        await db.Database.ExecuteSqlRawAsync(
            "SELECT setval('\"seq_receipt_number\"', COALESCE((SELECT MAX(CAST(regexp_replace(\"Number\", '\\D', '', 'g') AS integer)) FROM \"MovementDocuments\" WHERE \"Type\" = 'Receipt'), 0) + 1, false);" +
            "SELECT setval('\"seq_shipment_number\"', COALESCE((SELECT MAX(CAST(regexp_replace(\"Number\", '\\D', '', 'g') AS integer)) FROM \"MovementDocuments\" WHERE \"Type\" = 'Shipment'), 0) + 1, false);",
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static List<User> CreateUsers()
    {
        return
        [
            new User { Login = "admin", PasswordHash = PasswordHasher.Hash("Admin123"), FullName = "Иванова Анна", Role = UserRole.Administrator },
            new User { Login = "store", PasswordHash = PasswordHasher.Hash("Store123"), FullName = "Петров Сергей", Role = UserRole.Storekeeper }
        ];
    }

    private static Dictionary<string, Category> CreateCategories()
    {
        var names = new[]
        {
            "Компьютерная техника", "Периферия", "Расходные материалы", "Бумага и канцтовары",
            "Упаковка", "Сетевое оборудование", "Накопители"
        };
        return names.ToDictionary(x => x, x => new Category { Name = x });
    }

    private static List<Warehouse> CreateWarehouses()
    {
        var main = new Warehouse { Name = "Основной склад", Address = "г. Волгоград, ул. Рабоче-Крестьянская, 12" };
        var supply = new Warehouse { Name = "Склад расходников", Address = "г. Волгоград, ул. Козловская, 40" };

        foreach (var row in "ABCDE")
        {
            for (var i = 1; i <= 10; i++)
            {
                main.Cells.Add(new Cell { Code = $"{row}-{i:00}", Capacity = 100 });
            }
        }

        foreach (var row in "ABC")
        {
            for (var i = 1; i <= 10; i++)
            {
                supply.Cells.Add(new Cell { Code = $"{row}-{i:00}", Capacity = 100 });
            }
        }

        return [main, supply];
    }

    private static List<Counterparty> CreateCounterparties()
    {
        return
        [
            new Counterparty { Name = "ООО «Технопоставка»", Kind = CounterpartyKind.Supplier, Phone = "+7 (8442) 55-10-20" },
            new Counterparty { Name = "ООО «КомпМир»", Kind = CounterpartyKind.Supplier, Phone = "+7 (8442) 60-33-14" },
            new Counterparty { Name = "ИП Громов А. В.", Kind = CounterpartyKind.Supplier, Phone = "+7 (937) 410-22-18" },
            new Counterparty { Name = "ООО «Офис-Снаб»", Kind = CounterpartyKind.Supplier, Phone = "+7 (8442) 72-45-90" },
            new Counterparty { Name = "ООО «Вектор»", Kind = CounterpartyKind.Customer, Phone = "+7 (8442) 38-77-01" },
            new Counterparty { Name = "АО «Волгоградстрой»", Kind = CounterpartyKind.Customer, Phone = "+7 (8442) 26-14-50" },
            new Counterparty { Name = "ИП Белова Н. С.", Kind = CounterpartyKind.Customer, Phone = "+7 (904) 770-31-62" },
            new Counterparty { Name = "МБОУ Лицей № 8", Kind = CounterpartyKind.Customer, Phone = "+7 (8442) 33-90-12" }
        ];
    }

    private static List<Product> CreateProducts(Dictionary<string, Category> categories, List<Warehouse> warehouses)
    {
        var items = new (string Sku, string Name, string Category, string Unit, decimal Min, int Warehouse)[]
        {
            ("NB-0012", "Ноутбук Lenovo ThinkPad", "Компьютерная техника", "шт", 8, 0),
            ("MN-0027", "Монитор Dell 24\"", "Компьютерная техника", "шт", 5, 0),
            ("PC-0033", "Системный блок HP ProDesk", "Компьютерная техника", "шт", 5, 0),
            ("PR-0041", "Принтер HP LaserJet Pro", "Компьютерная техника", "шт", 3, 0),
            ("MS-0185", "Мышь Logitech M185", "Периферия", "шт", 15, 0),
            ("KB-0120", "Клавиатура Logitech K120", "Периферия", "шт", 15, 0),
            ("WC-0920", "Веб-камера Logitech C920", "Периферия", "шт", 5, 0),
            ("HP-0510", "Наушники Sony WH-CH510", "Периферия", "шт", 6, 0),
            ("RT-0006", "Роутер TP-Link Archer C6", "Сетевое оборудование", "шт", 6, 0),
            ("SW-0108", "Коммутатор D-Link 8 портов", "Сетевое оборудование", "шт", 4, 0),
            ("CB-0305", "Кабель UTP cat5e, бухта 305 м", "Сетевое оборудование", "бух", 3, 0),
            ("PT-0001", "Патч-корд 1 м", "Сетевое оборудование", "шт", 30, 0),
            ("FL-0064", "Флешка Kingston 64 ГБ", "Накопители", "шт", 20, 0),
            ("SS-0500", "SSD Samsung 500 ГБ", "Накопители", "шт", 8, 0),
            ("HD-1000", "Внешний диск WD 1 ТБ", "Накопители", "шт", 5, 0),
            ("CR-0085", "Картридж HP 85A", "Расходные материалы", "шт", 10, 1),
            ("CR-0725", "Картридж Canon 725", "Расходные материалы", "шт", 10, 1),
            ("TN-1160", "Тонер Kyocera TK-1160", "Расходные материалы", "шт", 4, 1),
            ("PH-0004", "Фотобумага А4 глянцевая", "Расходные материалы", "пач", 5, 1),
            ("PP-0104", "Бумага офисная А4", "Бумага и канцтовары", "пач", 50, 1),
            ("FD-0030", "Папка-регистратор", "Бумага и канцтовары", "шт", 30, 1),
            ("PN-0020", "Ручка шариковая синяя", "Бумага и канцтовары", "уп", 20, 1),
            ("ST-0010", "Степлер Kangaro", "Бумага и канцтовары", "шт", 10, 1),
            ("BL-0005", "Блокнот А5 на спирали", "Бумага и канцтовары", "шт", 25, 1),
            ("SC-0048", "Скотч упаковочный", "Упаковка", "рул", 40, 1),
            ("BX-4030", "Коробка картонная 40×30", "Упаковка", "шт", 60, 1),
            ("ST-0120", "Плёнка стрейч", "Упаковка", "рул", 20, 1),
            ("BP-0050", "Плёнка пузырчатая", "Упаковка", "рул", 10, 1),
            ("LB-0100", "Этикетки самоклеящиеся", "Упаковка", "рул", 15, 1),
            ("MK-0006", "Маркер перманентный", "Бумага и канцтовары", "уп", 12, 1)
        };

        var cursor = new int[warehouses.Count];
        var list = new List<Product>();
        foreach (var item in items)
        {
            var cell = warehouses[item.Warehouse].Cells[cursor[item.Warehouse]++];
            list.Add(new Product
            {
                Sku = item.Sku,
                Name = item.Name,
                CategoryId = categories[item.Category].Id,
                Unit = item.Unit,
                MinQuantity = item.Min,
                CellId = cell.Id,
                Barcode = Ean13.WithCheckDigit($"4600104{list.Count + 1:00000}"),
                Balance = new StockBalance { Quantity = 0 }
            });
        }

        return list;
    }

    private static List<MovementDocument> CreateHistory(
        List<Product> products,
        List<Counterparty> counterparties,
        User user,
        DateTime today)
    {
        var random = new Random(2026);
        var suppliers = counterparties.Where(x => x.Kind == CounterpartyKind.Supplier).ToList();
        var customers = counterparties.Where(x => x.Kind == CounterpartyKind.Customer).ToList();
        var operations = new List<(DateTime Day, MovementType Type, Product Product, decimal Quantity)>();

        var targets = new Dictionary<string, decimal>
        {
            ["CR-0085"] = 4,
            ["PP-0104"] = 38,
            ["MN-0027"] = 0,
            ["FD-0030"] = 22,
            ["SC-0048"] = 41,
            ["NB-0012"] = 12,
            ["MS-0185"] = 17,
            ["HD-1000"] = 3,
            ["TN-1160"] = 2,
            ["PN-0020"] = 90
        };

        foreach (var product in products)
        {
            decimal final = targets.TryGetValue(product.Sku, out var fixedValue)
                ? fixedValue
                : Math.Round(product.MinQuantity * (decimal)(1.2 + random.NextDouble() * 4.5));
            final = Math.Min(final, 95);

            var shipmentsCount = random.Next(3, 6);
            decimal shipped = 0;
            var shipments = new List<(DateTime, decimal)>();
            for (var i = 0; i < shipmentsCount; i++)
            {
                var part = Math.Max(1, Math.Round(product.MinQuantity * (decimal)(0.2 + random.NextDouble() * 0.8)));
                if (final + shipped + part > 100)
                {
                    break;
                }

                shipped += part;
                shipments.Add((today.Date.AddDays(-random.Next(0, 55)), part));
            }

            var firstDay = shipments.Count == 0
                ? today.Date.AddDays(-60)
                : shipments.Min(x => x.Item1).AddDays(-random.Next(2, 6));
            var total = final + shipped;
            if (total > 0)
            {
                operations.Add((firstDay, MovementType.Receipt, product, total));
            }

            foreach (var (day, part) in shipments)
            {
                operations.Add((day, MovementType.Shipment, product, part));
            }
        }

        var documents = new List<MovementDocument>();
        var counters = new Dictionary<MovementType, int>
        {
            [MovementType.Receipt] = 0,
            [MovementType.Shipment] = 0
        };

        foreach (var group in operations.OrderBy(x => x.Day).GroupBy(x => (x.Day, x.Type)))
        {
            foreach (var chunk in group.Chunk(3))
            {
                var type = group.Key.Type;
                counters[type]++;
                var party = type == MovementType.Receipt
                    ? suppliers[random.Next(suppliers.Count)]
                    : customers[random.Next(customers.Count)];
                var document = new MovementDocument
                {
                    Number = $"{(type == MovementType.Receipt ? "ПР-" : "РС-")}{counters[type]:000000}",
                    Type = type,
                    CreatedAt = DateTime.SpecifyKind(group.Key.Day.AddHours(8 + random.Next(0, 10)).AddMinutes(random.Next(0, 60)), DateTimeKind.Utc),
                    CounterpartyId = party.Id,
                    UserId = user.Id
                };
                foreach (var line in chunk)
                {
                    document.Lines.Add(new MovementLine { ProductId = line.Product.Id, Quantity = line.Quantity });
                }

                documents.Add(document);
            }
        }

        var balances = documents
            .SelectMany(d => d.Lines.Select(l => (l.ProductId, Delta: d.Type == MovementType.Receipt ? l.Quantity : -l.Quantity)))
            .GroupBy(x => x.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Delta));
        foreach (var product in products)
        {
            product.Balance!.Quantity = balances.GetValueOrDefault(product.Id);
        }

        return documents;
    }
}
