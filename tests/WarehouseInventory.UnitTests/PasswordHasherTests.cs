using WarehouseInventory.Data.Services;

namespace WarehouseInventory.UnitTests;

public class PasswordHasherTests
{
    [Fact]
    public void Verify_CorrectPassword_ReturnsTrue()
    {
        var hash = PasswordHasher.Hash("Admin123");

        Assert.True(PasswordHasher.Verify("Admin123", hash));
    }

    [Fact]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        var hash = PasswordHasher.Hash("Admin123");

        Assert.False(PasswordHasher.Verify("admin123", hash));
    }

    [Fact]
    public void Hash_SamePassword_GivesDifferentHashes()
    {
        Assert.NotEqual(PasswordHasher.Hash("Store123"), PasswordHasher.Hash("Store123"));
    }

    [Fact]
    public void Verify_BrokenHash_ReturnsFalse()
    {
        Assert.False(PasswordHasher.Verify("Admin123", "abc"));
    }
}
