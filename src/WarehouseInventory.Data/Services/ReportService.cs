using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class ReportService
{
    private readonly DbFactory _factory;

    public ReportService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<List<TurnoverRow>> GetTurnoverAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var start = DateTime.SpecifyKind(from.Date, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(to.Date.AddDays(1), DateTimeKind.Utc);

        var rows = await db.Products.AsNoTracking()
            .OrderBy(x => x.Sku)
            .Select(x => new
            {
                x.Sku,
                x.Name,
                x.Unit,
                Receipts = db.MovementLines
                    .Where(l => l.ProductId == x.Id && l.Document!.CancelledAt == null && l.Document.Type == MovementType.Receipt
                        && l.Document.CreatedAt >= start && l.Document.CreatedAt < end)
                    .Sum(l => (decimal?)l.Quantity) ?? 0m,
                Shipments = db.MovementLines
                    .Where(l => l.ProductId == x.Id && l.Document!.CancelledAt == null && l.Document.Type == MovementType.Shipment
                        && l.Document.CreatedAt >= start && l.Document.CreatedAt < end)
                    .Sum(l => (decimal?)l.Quantity) ?? 0m,
                // Движения с начала периода и до сегодня: нужны, чтобы вычислить остаток на начало периода
                NetSinceStart = db.MovementLines
                    .Where(l => l.ProductId == x.Id && l.Document!.CancelledAt == null && l.Document.CreatedAt >= start)
                    .Sum(l => (decimal?)(l.Document!.Type == MovementType.Receipt ? l.Quantity : -l.Quantity)) ?? 0m,
                Balance = x.Balance != null ? x.Balance.Quantity : 0m
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x =>
        {
            var opening = x.Balance - x.NetSinceStart;
            return new TurnoverRow(x.Sku, x.Name, x.Unit, x.Receipts, x.Shipments, opening + x.Receipts - x.Shipments, opening);
        }).ToList();
    }

    /// <summary>Итоги по единицам измерения: штуки и килограммы не складываются между собой.</summary>
    public static List<UnitTotal> GroupByUnit(IEnumerable<TurnoverRow> rows)
    {
        return rows
            .GroupBy(x => x.Unit)
            .OrderBy(x => x.Key)
            .Select(g => new UnitTotal(g.Key, g.Sum(x => x.Receipts), g.Sum(x => x.Shipments)))
            .ToList();
    }

    /// <summary>Единицы измерения, по которым были движения за период: для выбора на графике.</summary>
    public async Task<List<string>> GetUnitsAsync(int days, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var start = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(1 - days), DateTimeKind.Utc);
        return await db.MovementLines.AsNoTracking()
            .Where(x => x.Document!.CreatedAt >= start && x.Document.CancelledAt == null)
            .Select(x => x.Product!.Unit)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Приход и расход по дням в одной единице измерения.
    /// Штуки, килограммы и литры не складываются: график строится для выбранной единицы.
    /// </summary>
    public async Task<List<DailyPoint>> GetDailyAsync(int days, string unit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unit);
        await using var db = _factory.Create();
        var start = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(1 - days), DateTimeKind.Utc);
        var lines = await db.MovementLines.AsNoTracking()
            .Where(x => x.Document!.CreatedAt >= start && x.Document.CancelledAt == null && x.Product!.Unit == unit)
            .Select(x => new { x.Document!.CreatedAt, x.Document.Type, x.Quantity })
            .ToListAsync(cancellationToken);

        var result = new List<DailyPoint>();
        for (var i = 0; i < days; i++)
        {
            var day = start.AddDays(i);
            var dayLines = lines.Where(x => x.CreatedAt.Date == day.Date).ToList();
            result.Add(new DailyPoint(
                day,
                dayLines.Where(x => x.Type == MovementType.Receipt).Sum(x => x.Quantity),
                dayLines.Where(x => x.Type == MovementType.Shipment).Sum(x => x.Quantity),
                unit));
        }

        return result;
    }
}
