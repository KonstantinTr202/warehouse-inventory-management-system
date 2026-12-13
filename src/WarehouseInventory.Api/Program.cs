using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;
using WarehouseInventory.Api.Auth;
using WarehouseInventory.Contracts;
using WarehouseInventory.Data;
using WarehouseInventory.Data.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Default");

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) && builder.Environment.IsDevelopment())
{
    // Только для разработки: временный ключ, токены перестают действовать после перезапуска
    jwt.Key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
}

if (jwt.Key.Length < 32)
{
    throw new InvalidOperationException("Не задан секрет подписи токенов Jwt__Key (не короче 32 символов)");
}

builder.Services.Configure<JwtOptions>(o =>
{
    o.Key = jwt.Key;
    o.Issuer = jwt.Issuer;
    o.Audience = jwt.Audience;
    o.LifetimeMinutes = jwt.LifetimeMinutes;
});
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ClockSkew = TimeSpan.FromMinutes(1)
    });
builder.Services.AddAuthorization();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(new DbFactory(connectionString));
builder.Services.AddSingleton<MovementService>();
builder.Services.AddSingleton<ReportService>();
builder.Services.AddSingleton<CatalogService>();
builder.Services.AddSingleton<CounterpartyService>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<IStockUpdateService, DbStockUpdateService>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

var initializer = new DatabaseInitializer(app.Services.GetRequiredService<DbFactory>());
// Демо-пользователи и данные — только в Development и только если не отключены явно (Seed__DemoData=false)
var seedDemo = app.Environment.IsDevelopment() && app.Configuration.GetValue("Seed:DemoData", true);
await initializer.InitializeAsync(DateTime.UtcNow, seedDemoData: seedDemo);

var adminLogin = app.Configuration["Seed:AdminLogin"];
var adminPassword = app.Configuration["Seed:AdminPassword"];
if (!string.IsNullOrWhiteSpace(adminLogin) && !string.IsNullOrEmpty(adminPassword))
{
    await initializer.EnsureFirstAdministratorAsync(adminLogin, adminPassword);
}

// В рабочем окружении демонстрационные учётные записи (admin/Admin123, store/Store123) недопустимы
if (!app.Environment.IsDevelopment() && await initializer.HasDemoCredentialsAsync())
{
    throw new InvalidOperationException(
        "В базе найдены демонстрационные учётные записи с паролями по умолчанию. Смените пароли или отключите эти учётные записи перед запуском в рабочем окружении");
}

// Единая обработка необработанных ошибок: без стека и деталей наружу
app.UseExceptionHandler(errors => errors.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    app.Logger.LogError(exception, "Необработанная ошибка запроса {Path}", context.Request.Path);
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { message = "Внутренняя ошибка сервера" });
}));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program
{
}
