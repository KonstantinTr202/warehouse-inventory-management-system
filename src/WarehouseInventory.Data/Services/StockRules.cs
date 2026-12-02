namespace WarehouseInventory.Data.Services;

public enum StockStatus
{
    Empty,
    Critical,
    Low,
    Normal,
    Full
}

public static class StockRules
{
    public static StockStatus GetStatus(decimal quantity, decimal minQuantity, decimal capacity)
    {
        if (quantity <= 0)
        {
            return StockStatus.Empty;
        }

        if (minQuantity > 0 && quantity < minQuantity * 0.5m)
        {
            return StockStatus.Critical;
        }

        if (minQuantity > 0 && quantity < minQuantity)
        {
            return StockStatus.Low;
        }

        if (capacity > 0 && quantity >= capacity * 0.8m)
        {
            return StockStatus.Full;
        }

        return StockStatus.Normal;
    }

    public static string GetStatusName(StockStatus status)
    {
        return status switch
        {
            StockStatus.Empty => "Нет в наличии",
            StockStatus.Critical => "Критично",
            StockStatus.Low => "Мало",
            StockStatus.Full => "Почти полно",
            _ => "В норме"
        };
    }
}
