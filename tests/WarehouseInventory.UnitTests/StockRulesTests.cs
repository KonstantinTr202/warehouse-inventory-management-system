using WarehouseInventory.Data.Services;

namespace WarehouseInventory.UnitTests;

public class StockRulesTests
{
    [Fact]
    public void GetStatus_ZeroQuantity_ReturnsEmpty()
    {
        Assert.Equal(StockStatus.Empty, StockRules.GetStatus(0, 10, 100));
    }

    [Fact]
    public void GetStatus_LessThanHalfOfMinimum_ReturnsCritical()
    {
        Assert.Equal(StockStatus.Critical, StockRules.GetStatus(4, 10, 100));
    }

    [Fact]
    public void GetStatus_BelowMinimum_ReturnsLow()
    {
        Assert.Equal(StockStatus.Low, StockRules.GetStatus(8, 10, 100));
    }

    [Fact]
    public void GetStatus_AboveMinimum_ReturnsNormal()
    {
        Assert.Equal(StockStatus.Normal, StockRules.GetStatus(40, 10, 100));
    }

    [Fact]
    public void GetStatus_NearCapacity_ReturnsFull()
    {
        Assert.Equal(StockStatus.Full, StockRules.GetStatus(85, 10, 100));
    }
}

public class Ean13Tests
{
    [Fact]
    public void WithCheckDigit_KnownCode_ReturnsValidCode()
    {
        Assert.Equal("4006381333931", Ean13.WithCheckDigit("400638133393"));
    }

    [Fact]
    public void IsValid_WrongCheckDigit_ReturnsFalse()
    {
        Assert.False(Ean13.IsValid("4006381333932"));
    }

    [Fact]
    public void IsValid_Letters_ReturnsFalse()
    {
        Assert.False(Ean13.IsValid("40063813339ab"));
    }
}
