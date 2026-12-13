using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;

namespace WarehouseInventory.IntegrationTests;

/// <summary>
/// HTTP-тесты проверяют не только статус, но и тело ответа и фактическое изменение данных.
/// Тестовые данные (товары, пользователи) создаются фикстурой, демо-данные отключены.
/// </summary>
[Collection("database")]
public class ApiAccessTests : IDisposable
{
    private readonly DatabaseFixture _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    public ApiAccessTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            // UseSetting применяется до чтения конфигурации в Program.cs
            builder.UseSetting("ConnectionStrings:Default", fixture.ConnectionString);
            builder.UseSetting("Jwt:Key", "test-secret-key-test-secret-key-0123456789");
            builder.UseSetting("Seed:DemoData", "false");
        });
    }

    public void Dispose() => _factory.Dispose();

    private async Task<HttpClient> ClientAsync(string login, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { login, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(body.GetProperty("token").GetString()));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
        return client;
    }

    [Fact]
    public async Task Receipt_WithoutToken_Returns401_AndDoesNotChangeStock()
    {
        var product = await _fixture.CreateProductAsync(10);

        var response = await _factory.CreateClient().PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(10, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { login = DatabaseFixture.AdminLogin, password = "wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_InactiveUser_Returns401()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { login = DatabaseFixture.InactiveLogin, password = DatabaseFixture.InactivePassword });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Receipt_WithStorekeeperToken_Returns200_ChangesBalance_AndStoresUser()
    {
        var product = await _fixture.CreateProductAsync(10);
        var documentId = Guid.NewGuid();
        var client = await ClientAsync(DatabaseFixture.StorekeeperLogin, DatabaseFixture.StorekeeperPassword);

        var response = await client.PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(product.Id, _fixture.WarehouseId, 5, documentId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(15m, body.GetProperty("newBalance").GetDecimal());
        Assert.StartsWith("ПР-", body.GetProperty("documentNumber").GetString());
        Assert.Equal(15, await _fixture.GetBalanceAsync(product.Id));

        await using var db = _fixture.Factory.Create();
        var document = await db.MovementDocuments.SingleAsync(x => x.Id == documentId);
        Assert.Equal(_fixture.StorekeeperId, document.UserId);
    }

    [Fact]
    public async Task Shipment_SameDocumentIdTwice_SecondReturns409_AndAppliesOnce()
    {
        var product = await _fixture.CreateProductAsync(10);
        var client = await ClientAsync(DatabaseFixture.AdminLogin, DatabaseFixture.AdminPassword);
        var request = new DeductStockRequest(product.Id, _fixture.WarehouseId, 1, Guid.NewGuid(), "тест", _fixture.CustomerId);

        var first = await client.PostAsJsonAsync("/api/Movement/shipment", request);
        var second = await client.PostAsJsonAsync("/api/Movement/shipment", request);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var body = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("DUPLICATE_DOCUMENT", body.GetProperty("error").GetString());
        Assert.Equal(9, await _fixture.GetBalanceAsync(product.Id));
    }

    [Fact]
    public async Task Shipment_TooMuch_Returns400_WithErrorCodeAndBalance()
    {
        var product = await _fixture.CreateProductAsync(3);
        var client = await ClientAsync(DatabaseFixture.StorekeeperLogin, DatabaseFixture.StorekeeperPassword);

        var response = await client.PostAsJsonAsync("/api/Movement/shipment",
            new DeductStockRequest(product.Id, _fixture.WarehouseId, 5, Guid.NewGuid(), null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INSUFFICIENT_STOCK", body.GetProperty("error").GetString());
        Assert.Equal(3m, body.GetProperty("currentBalance").GetDecimal());
    }

    [Fact]
    public async Task Receipt_UnknownProduct_Returns404()
    {
        var client = await ClientAsync(DatabaseFixture.AdminLogin, DatabaseFixture.AdminPassword);

        var response = await client.PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PRODUCT_NOT_FOUND", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Reports_WithStorekeeperToken_Returns403()
    {
        var client = await ClientAsync(DatabaseFixture.StorekeeperLogin, DatabaseFixture.StorekeeperPassword);

        var response = await client.GetAsync("/api/reports/turnover?from=2026-01-01&to=2026-01-31");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Reports_WithAdminToken_Returns200_WithOpeningAndClosing()
    {
        var product = await _fixture.CreateProductAsync(10);
        var client = await ClientAsync(DatabaseFixture.AdminLogin, DatabaseFixture.AdminPassword);
        var today = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");

        var response = await client.GetAsync($"/api/reports/turnover?from={today}&to={today}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rows = await response.Content.ReadFromJsonAsync<JsonElement>();
        var row = rows.EnumerateArray().Single(x => x.GetProperty("sku").GetString() == product.Sku);
        Assert.Equal(10m, row.GetProperty("opening").GetDecimal());
        Assert.Equal(10m, row.GetProperty("closing").GetDecimal());
        Assert.Equal("шт", row.GetProperty("unit").GetString());
    }

    [Fact]
    public async Task Reports_WithoutToken_Returns401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/reports/turnover?from=2026-01-01&to=2026-01-31");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task History_And_Document_ReturnFullDocumentWithUser()
    {
        var product = await _fixture.CreateProductAsync(10);
        var documentId = Guid.NewGuid();
        var client = await ClientAsync(DatabaseFixture.StorekeeperLogin, DatabaseFixture.StorekeeperPassword);
        var post = await client.PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(product.Id, _fixture.WarehouseId, 2, documentId, _fixture.SupplierId, "через API"));
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);

        var history = await client.GetFromJsonAsync<JsonElement>("/api/movements/history?type=Receipt&take=500");
        var row = history.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == documentId);
        Assert.Equal("Тестовый кладовщик", row.GetProperty("user").GetString());
        Assert.Equal("Тестовый поставщик", row.GetProperty("counterparty").GetString());

        var document = await client.GetFromJsonAsync<JsonElement>($"/api/movements/{documentId}");
        Assert.Equal("через API", document.GetProperty("comment").GetString());
        Assert.Equal(1, document.GetProperty("lines").GetArrayLength());
    }

    [Fact]
    public async Task Items_And_Stock_ReturnCreatedProduct()
    {
        var product = await _fixture.CreateProductAsync(7);
        var client = await ClientAsync(DatabaseFixture.StorekeeperLogin, DatabaseFixture.StorekeeperPassword);

        var items = await client.GetFromJsonAsync<JsonElement>($"/api/items?search={product.Sku}");
        var stock = await client.GetFromJsonAsync<JsonElement>("/api/stock");

        Assert.Equal(product.Id, Assert.Single(items.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(7m, stock.EnumerateArray().Single(x => x.GetProperty("itemId").GetGuid() == product.Id).GetProperty("quantity").GetDecimal());
    }
}
