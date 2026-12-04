using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Contracts;

namespace WarehouseInventory.IntegrationTests;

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
        });
    }

    public void Dispose() => _factory.Dispose();

    private async Task<string> LoginAsync(string login, string password)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    private async Task<(Guid ProductId, Guid WarehouseId)> FindStockedProductAsync()
    {
        await using var db = _fixture.Factory.Create();
        var row = await db.Products.Where(x => x.Cell != null)
            .Select(x => new { x.Id, WarehouseId = x.Cell!.WarehouseId }).FirstAsync();
        return (row.Id, row.WarehouseId);
    }

    [Fact]
    public async Task Receipt_WithoutToken_Returns401()
    {
        var (productId, warehouseId) = await FindStockedProductAsync();

        var response = await _factory.CreateClient().PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(productId, warehouseId, 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = "admin", password = "wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Receipt_WithStorekeeperToken_IsAccepted()
    {
        var (productId, warehouseId) = await FindStockedProductAsync();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync("store", "Store123"));

        var response = await client.PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(productId, warehouseId, 1, Guid.NewGuid()));

        // Либо проведено, либо отклонено по бизнес-правилу (ячейка заполнена), но не 401/403
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Shipment_SameDocumentIdTwice_SecondReturns409()
    {
        var (productId, warehouseId) = await FindStockedProductAsync();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync("admin", "Admin123"));
        var request = new DeductStockRequest(productId, warehouseId, 0.001m, Guid.NewGuid(), "тест");

        var first = await client.PostAsJsonAsync("/api/Movement/shipment", request);
        var second = await client.PostAsJsonAsync("/api/Movement/shipment", request);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Receipt_UnknownProduct_Returns404()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync("admin", "Admin123"));

        var response = await client.PostAsJsonAsync("/api/Movement/receipt",
            new AddStockRequest(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
