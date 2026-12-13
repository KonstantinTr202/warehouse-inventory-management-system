using Microsoft.Extensions.Configuration;
using WarehouseInventory.Data;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Desktop.Infrastructure;

public static class AppServices
{
    public static DbFactory Factory { get; private set; } = null!;
    public static AuthService Auth { get; private set; } = null!;
    public static CatalogService Catalog { get; private set; } = null!;
    public static WarehouseService Warehouses { get; private set; } = null!;
    public static CounterpartyService Counterparties { get; private set; } = null!;
    public static MovementService Movements { get; private set; } = null!;
    public static ReportService Reports { get; private set; } = null!;
    public static User? CurrentUser { get; set; }

    public static async Task InitializeAsync()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddEnvironmentVariables("WAREHOUSE_")
            .Build();

        var connection = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("В appsettings.json не задана строка подключения Default");

        Factory = new DbFactory(connection);
        Auth = new AuthService(Factory);
        Catalog = new CatalogService(Factory);
        Warehouses = new WarehouseService(Factory);
        Counterparties = new CounterpartyService(Factory);
        Movements = new MovementService(Factory);
        Reports = new ReportService(Factory);

        // Демо-данные (учётки admin/store, товары, история) создаются только по явному флагу
        // WAREHOUSE_Seed__DemoData=true. По умолчанию — рабочий режим без демо-пользователей.
        var seedDemo = bool.TryParse(configuration["Seed:DemoData"], out var demo) && demo;
        var initializer = new DatabaseInitializer(Factory);
        await initializer.InitializeAsync(DateTime.UtcNow, seedDemoData: seedDemo);

        var adminLogin = configuration["Seed:AdminLogin"];
        var adminPassword = configuration["Seed:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminLogin) && !string.IsNullOrEmpty(adminPassword))
        {
            await initializer.EnsureFirstAdministratorAsync(adminLogin, adminPassword);
        }
    }
}
