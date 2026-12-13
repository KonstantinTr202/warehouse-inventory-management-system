namespace WarehouseInventory.IntegrationTests;

public class DatabaseFixtureGuardTests
{
    [Theory]
    [InlineData("Host=localhost;Database=warehouse;Username=u;Password=p")]
    [InlineData("Host=localhost;Database=warehouse_tests;Username=u;Password=p")]
    [InlineData("Host=localhost;Database=prod_tests;Username=u;Password=p")]
    [InlineData("Host=localhost;Username=u;Password=p")]
    public void NonIsolatedDatabaseName_IsRefused(string connection)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseFixture.EnsureTestDatabase(connection));
    }

    [Fact]
    public void IsolatedConnection_GetsUniqueTestDatabase_AndIgnoresGivenName()
    {
        var first = DatabaseFixture.BuildIsolatedConnection("Host=localhost;Database=warehouse;Username=u;Password=p");
        var second = DatabaseFixture.BuildIsolatedConnection("Host=localhost;Database=warehouse;Username=u;Password=p");

        DatabaseFixture.EnsureTestDatabase(first);
        DatabaseFixture.EnsureTestDatabase(second);
        Assert.NotEqual(first, second);
        Assert.DoesNotContain("Database=warehouse;", first);
    }
}
