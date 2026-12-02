using Microsoft.EntityFrameworkCore;

namespace WarehouseInventory.Data;

public class DbFactory
{
    private readonly DbContextOptions<AppDbContext> _options;

    public DbFactory(string connectionString)
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;
    }

    public AppDbContext Create()
    {
        return new AppDbContext(_options);
    }
}
