using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class CounterpartyService
{
    private readonly DbFactory _factory;

    public CounterpartyService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<List<Counterparty>> GetAllAsync(CounterpartyKind? kind = null, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var query = db.Counterparties.AsNoTracking().AsQueryable();
        if (kind is not null)
        {
            query = query.Where(x => x.Kind == kind);
        }

        return await query.OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }

    public async Task<OperationResult> SaveAsync(Counterparty counterparty, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(counterparty.Name))
        {
            return new OperationResult(false, "Введите название контрагента");
        }

        await using var db = _factory.Create();
        var existing = await db.Counterparties.FirstOrDefaultAsync(x => x.Id == counterparty.Id, cancellationToken);
        if (existing is null)
        {
            db.Counterparties.Add(new Counterparty
            {
                Id = counterparty.Id,
                Name = counterparty.Name.Trim(),
                Kind = counterparty.Kind,
                Phone = counterparty.Phone.Trim()
            });
        }
        else
        {
            existing.Name = counterparty.Name.Trim();
            existing.Kind = counterparty.Kind;
            existing.Phone = counterparty.Phone.Trim();
        }

        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Контрагент сохранён");
    }

    public async Task<OperationResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var item = await db.Counterparties.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null)
        {
            return new OperationResult(false, "Контрагент не найден");
        }

        db.Counterparties.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        return new OperationResult(true, "Контрагент удалён");
    }
}
