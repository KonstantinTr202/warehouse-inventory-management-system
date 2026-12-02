using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class AuthService
{
    private readonly DbFactory _factory;

    public AuthService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<User?> LoginAsync(string login, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        await using var db = _factory.Create();
        var user = await db.Users.FirstOrDefaultAsync(x => x.Login == login.Trim() && x.IsActive, cancellationToken);
        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
        {
            return null;
        }

        return user;
    }
}
