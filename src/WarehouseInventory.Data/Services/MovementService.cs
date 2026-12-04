using Microsoft.EntityFrameworkCore;
using Npgsql;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class MovementService
{
    public const decimal MaxQuantity = 999_999_999.999m;
    public const int MaxCommentLength = 300;

    private readonly DbFactory _factory;

    public MovementService(DbFactory factory)
    {
        _factory = factory;
    }

    public async Task<MovementResult> RegisterAsync(MovementRequest request, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(request.Type))
        {
            return new MovementResult(false, "INVALID_TYPE", "Неизвестный тип операции");
        }

        if (request.Comment is { Length: > MaxCommentLength })
        {
            return new MovementResult(false, "COMMENT_TOO_LONG", $"Комментарий не длиннее {MaxCommentLength} символов");
        }

        if (request.Lines.Count == 0)
        {
            return new MovementResult(false, "EMPTY_DOCUMENT", "Добавьте хотя бы одну строку");
        }

        if (request.Lines.Any(x => x.Quantity <= 0))
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Количество должно быть больше нуля");
        }

        if (request.Lines.Any(x => x.Quantity > MaxQuantity || decimal.Round(x.Quantity, 3) != x.Quantity))
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Количество: не больше 999 999 999,999 и не более 3 знаков после запятой");
        }

        var merged = request.Lines
            .GroupBy(x => x.ProductId)
            .Select(g => new MovementLineRequest(g.Key, g.Sum(x => x.Quantity)))
            .ToList();

        await using var db = _factory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var documentId = request.DocumentId ?? Guid.NewGuid();
        if (await db.MovementDocuments.AnyAsync(x => x.Id == documentId, cancellationToken))
        {
            return new MovementResult(false, "DUPLICATE_DOCUMENT", "Документ с таким идентификатором уже проведён");
        }

        if (request.UserId is { } userId && !await db.Users.AnyAsync(x => x.Id == userId, cancellationToken))
        {
            return new MovementResult(false, "USER_NOT_FOUND", "Пользователь не найден");
        }

        if (request.CounterpartyId is { } counterpartyId)
        {
            var kind = await db.Counterparties.Where(x => x.Id == counterpartyId)
                .Select(x => (CounterpartyKind?)x.Kind).FirstOrDefaultAsync(cancellationToken);
            if (kind is null)
            {
                return new MovementResult(false, "COUNTERPARTY_NOT_FOUND", "Контрагент не найден");
            }

            var expected = request.Type == MovementType.Receipt ? CounterpartyKind.Supplier : CounterpartyKind.Customer;
            if (kind != expected)
            {
                return new MovementResult(false, "COUNTERPARTY_KIND_MISMATCH",
                    request.Type == MovementType.Receipt ? "Для прихода нужен поставщик" : "Для расхода нужен покупатель");
            }
        }

        var ids = merged.Select(x => x.ProductId).ToList();
        var products = await db.Products.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        if (products.Count != ids.Count)
        {
            return new MovementResult(false, "PRODUCT_NOT_FOUND", "Товар не найден");
        }

        foreach (var line in merged)
        {
            var product = products[line.ProductId];
            if (request.Type == MovementType.Receipt)
            {
                var added = await db.StockBalances
                    .Where(x => x.ProductId == line.ProductId
                        && (x.Product!.CellId == null || x.Quantity + line.Quantity <= x.Product.Cell!.Capacity))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity + line.Quantity), cancellationToken);
                if (added == 0)
                {
                    return new MovementResult(false, "CELL_OVERFLOW", $"Не помещается в ячейку: {product.Name}");
                }
            }
            else
            {
                var taken = await db.StockBalances
                    .Where(x => x.ProductId == line.ProductId && x.Quantity >= line.Quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity - line.Quantity), cancellationToken);
                if (taken == 0)
                {
                    return new MovementResult(false, "INSUFFICIENT_STOCK", $"Недостаточно товара: {product.Name}");
                }
            }
        }

        var number = await NextNumberAsync(db, request.Type, cancellationToken);
        var document = new MovementDocument
        {
            Id = documentId,
            Number = number,
            Type = request.Type,
            CreatedAt = DateTime.UtcNow,
            CounterpartyId = request.CounterpartyId,
            UserId = request.UserId,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            Lines = merged.Select(x => new MovementLine { ProductId = x.ProductId, Quantity = x.Quantity }).ToList()
        };
        db.MovementDocuments.Add(document);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Параллельный запрос с тем же DocumentId успел раньше: транзакция откатится при освобождении
            return new MovementResult(false, "DUPLICATE_DOCUMENT", "Документ с таким идентификатором уже проведён");
        }

        var balances = await db.StockBalances.AsNoTracking()
            .Where(x => ids.Contains(x.ProductId))
            .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new MovementResult(true, null, "Документ проведён", documentId, number, balances);
    }

    public async Task<List<JournalRow>> GetJournalAsync(MovementType? type = null, int take = 100, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var query = db.MovementDocuments.AsNoTracking().AsQueryable();
        if (type is not null)
        {
            query = query.Where(x => x.Type == type);
        }

        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .Take(take)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Type,
                x.CreatedAt,
                Counterparty = x.Counterparty != null ? x.Counterparty.Name : string.Empty,
                User = x.User != null ? x.User.FullName : string.Empty,
                Lines = x.Lines.Select(l => new { l.Product!.Name, l.Quantity }).ToList()
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => new JournalRow(
            x.Id,
            x.Number,
            x.Type,
            x.CreatedAt,
            x.Counterparty,
            x.User,
            x.Lines.Count == 1 ? x.Lines[0].Name : $"{x.Lines[0].Name} и ещё {x.Lines.Count - 1}",
            x.Lines.Sum(l => l.Quantity))).ToList();
    }

    public async Task<List<DocumentLineRow>> GetDocumentLinesAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        return await db.MovementLines.AsNoTracking()
            .Where(x => x.DocumentId == documentId)
            .OrderBy(x => x.Product!.Sku)
            .Select(x => new DocumentLineRow(x.Product!.Sku, x.Product.Name, x.Product.Unit, x.Quantity))
            .ToListAsync(cancellationToken);
    }

    private static async Task<string> NextNumberAsync(AppDbContext db, MovementType type, CancellationToken cancellationToken)
    {
        var prefix = type == MovementType.Receipt ? "ПР-" : "РС-";
        var sequence = type == MovementType.Receipt ? AppDbContext.ReceiptSequence : AppDbContext.ShipmentSequence;
        // nextval атомарен: одновременные документы не получат один номер
#pragma warning disable EF1002 // имя sequence — константа, не пользовательский ввод
        var next = await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('\"{sequence}\"') AS \"Value\"")
            .SingleAsync(cancellationToken);
#pragma warning restore EF1002
        return $"{prefix}{next:000000}";
    }
}
