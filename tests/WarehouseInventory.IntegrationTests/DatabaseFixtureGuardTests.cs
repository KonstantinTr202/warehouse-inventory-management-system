namespace WarehouseInventory.IntegrationTests;

public class DatabaseFixtureGuardTests
{
    [Theory]
    [InlineData("Host=localhost;Database=warehouse;Username=u;Password=p")]
    [InlineData("Host=localhost;Username=u;Password=p")]
    public void WorkingDatabaseName_IsRefused(string connection)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseFixture.EnsureTestDatabase(connection));
    }

    [Fact]
    public void TestsSuffix_IsAccepted()
    {
        DatabaseFixture.EnsureTestDatabase("Host=localhost;Database=warehouse_tests;Username=u;Password=p");
    }
}
