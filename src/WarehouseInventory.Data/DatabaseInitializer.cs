using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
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
    private const long AdminLockKey = 7_302_002;

    /// <summary>Логины и пароли демонстрационных учётных записей. В рабочем окружении их быть не должно.</summary>
    public static readonly IReadOnlyList<(string Login, string Password)> DemoCredentials =
    [
        ("admin", "Admin123"),
        ("store", "Store123")
    ];

    /// <summary>
    /// Создаёт базу (если её нет), применяет миграции и добавляет обязательные справочные данные.
    /// Демонстрационные данные (пользователи, товары, история) добавляются только при <paramref name="seedDemoData"/> = true.
    /// По умолчанию демо-данные НЕ создаются: так безопасно для рабочего окружения.
    /// </summary>
    public async Task InitializeAsync(DateTime today, bool seedDemoData = false, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        await EnsureDatabaseAsync(db, cancellationToken);

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            // Общая блокировка: WPF-клиент и API могут стартовать одновременно
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_lock({LockKey})", cancellationToken);
            try
            {
                await MigrateAsync(db, cancellationToken);
                await SeedReferenceAsync(db, cancellationToken);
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

    /// <summary>
    /// Advisory lock берётся внутри самой базы, поэтому до него базы может ещё не быть.
    /// Если два процесса одновременно увидели, что базы нет, второй CREATE DATABASE завершится ошибкой
    /// duplicate_database (или нарушением уникальности pg_database) — это не ошибка, база уже создана соседом.
    /// </summary>
    private static async Task EnsureDatabaseAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (await creator.ExistsAsync(cancellationToken))
        {
            return;
        }

        try
        {
            await creator.CreateAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation)
        {
            // Базу параллельно создал другой экземпляр приложения
        }

        if (!await creator.ExistsAsync(cancellationToken))
        {
            throw new InvalidOperationException("Не удалось создать базу данных");
        }
    }

    /// <summary>
    /// Создаёт первого администратора, только если в базе ещё нет ни одного.
    /// Проверка и вставка выполняются под advisory lock: два одновременных запуска с разными логинами
    /// не создадут двух «первых» администраторов.
    /// </summary>
    public async Task<bool> EnsureFirstAdministratorAsync(string login, string password, string fullName = "Администратор", CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            throw new ArgumentException("Не задан логин первого администратора", nameof(login));
        }

        if (string.IsNullOrEmpty(password) || password.Length < 8)
        {
            throw new ArgumentException("Пароль первого администратора должен быть не короче 8 символов", nameof(password));
        }

        if (DemoCredentials.Any(x => x.Password == password))
        {
            throw new ArgumentException("Нельзя использовать пароль демонстрационной учётной записи", nameof(password));
        }

        await using var db = _factory.Create();
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_lock({AdminLockKey})", cancellationToken);
            try
            {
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
                catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Логин уже занят (например, кладовщиком с тем же логином)
                    throw new InvalidOperationException($"Логин «{login.Trim()}» уже занят, первый администратор не создан", ex);
                }

                return true;
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_unlock({AdminLockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>Есть ли в базе активная учётная запись с демонстрационным логином и паролем.</summary>
    public async Task<bool> HasDemoCredentialsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var logins = DemoCredentials.Select(x => x.Login).ToList();
        var users = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && logins.Contains(x.Login))
            .Select(x => new { x.Login, x.PasswordHash })
            .ToListAsync(cancellationToken);
        return users.Any(u => DemoCredentials.Any(d => d.Login == u.Login && PasswordHasher.Verify(d.Password, u.PasswordHash)));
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

    /// <summary>
    /// Обязательные справочные данные: категории и склады с ячейками. Нужны, чтобы в пустой рабочей базе
    /// можно было завести товар и провести приход. Добавляются один раз, повторный запуск ничего не дублирует.
    /// </summary>
    private static async Task SeedReferenceAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var hasCategories = await db.Categories.AnyAsync(cancellationToken);
        var hasWarehouses = await db.Warehouses.AnyAsync(cancellationToken);
        if (hasCategories && hasWarehouses)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!hasCategories)
        {
            db.Categories.AddRange(CreateCategories().Values);
        }

        if (!hasWarehouses)
        {
            db.Warehouses.AddRange(CreateWarehouses());
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    /// <summary>Демонстрационные данные для учебной базы: только в совсем пустую базу (нет пользователей и товаров).</summary>
    private static async Task SeedDemoAsync(AppDbContext db, DateTime today, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(cancellationToken) || await db.Products.AnyAsync(cancellationToken))
        {
            return;
        }

        var categories = await db.Categories.ToDictionaryAsync(x => x.Name, cancellationToken);
        foreach (var (name, category) in CreateCategories())
        {
            if (!categories.ContainsKey(name))
            {
                categories[name] = category;
                db.Categories.Add(category);
            }
        }

        var warehouses = await db.Warehouses.Include(x => x.Cells).OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var cells = warehouses.Select(w => w.Cells.OrderBy(c => c.Code).ToList()).ToList();
        if (cells.Count < 2 || cells[0].Count < 15 || cells[1].Count < 15)
        {
            // Структура складов уже изменена пользователем: демо-товары не раскладываем
            return;
        }

        // Все демо-данные добавляются одной транзакцией: либо всё, либо ничего
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var users = CreateUsers();
        var counterparties = CreateCounterparties();
        var products = CreateProducts(categories, cells);

        db.Users.AddRange(users);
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

    private static List<Product> CreateProducts(Dictionary<string, Category> categories, List<List<Cell>> warehouses)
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
            var cell = warehouses[item.Warehouse][cursor[item.Warehouse]++];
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
