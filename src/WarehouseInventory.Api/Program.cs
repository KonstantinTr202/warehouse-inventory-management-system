using WarehouseInventory.Contracts;
using WarehouseInventory.Data;
using WarehouseInventory.Data.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Не задана строка подключения Default");

builder.Services.AddControllers();
builder.Services.AddSingleton(new DbFactory(connectionString));
builder.Services.AddSingleton<MovementService>();
builder.Services.AddSingleton<IStockUpdateService, DbStockUpdateService>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await new DatabaseInitializer(app.Services.GetRequiredService<DbFactory>()).InitializeAsync(DateTime.UtcNow);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthorization();
app.MapControllers();

app.Run();
