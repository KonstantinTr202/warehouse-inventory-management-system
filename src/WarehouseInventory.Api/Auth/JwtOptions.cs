namespace WarehouseInventory.Api.Auth;

public class JwtOptions
{
    public const string Section = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "WarehouseInventory";
    public string Audience { get; set; } = "WarehouseInventory.Clients";
    public int LifetimeMinutes { get; set; } = 60;
}
