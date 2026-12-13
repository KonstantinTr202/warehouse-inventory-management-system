using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data.Services;

public class MovementService
{
    public const decimal MaxQuantity = 999_999_999.999m;
    public const int MaxCommentLength = 300;

    private readonly DbFactory _factory;
    private readonly ILogger<MovementService> _logger;

    public MovementService(DbFactory factory, ILogger<MovementService>? logger = null)
    {
        _factory = factory;
        _logger = logger ?? NullLogger<MovementService>.Instance;
    }

    public async Task<MovementResult> RegisterAsync(MovementRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await RegisterCoreAsync(request, cancellationToken);
        if (result.Success)
        {
            _logger.LogInformation(
                "Проведён документ {Number} ({DocumentId}): тип {Type}, строк {LineCount}, пользователь {UserId}, контрагент {CounterpartyId}",
                result.Number, result.DocumentId, request.Type, request.Lines.Count, request.UserId, request.CounterpartyId);
        }
        else
        {
            _logger.LogWarning(
                "Документ отклонён: тип {Type}, код {ErrorCode}, пользователь {UserId}, документ {DocumentId}",
                request.Type, result.ErrorCode, request.UserId, request.DocumentId);
        }

        return result;
    }

    private async Task<MovementResult> RegisterCoreAsync(MovementRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Type))
        {
            return new MovementResult(false, "INVALID_TYPE", "Неизвестный тип операции");
        }

        if (request.Comment is { Length: > MaxCommentLength })
        {
            return new MovementResult(false, "COMMENT_TOO_LONG", $"Комментарий не длиннее {MaxCommentLength} символов");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            return new MovementResult(false, "EMPTY_DOCUMENT", "Добавьте хотя бы одну строку");
        }

        if (request.Lines.Any(x => x.Quantity <= 0))
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Количество должно быть больше нуля");
        }

        if (request.Lines.Any(x => !IsValidQuantity(x.Quantity)))
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Количество: не больше 999 999 999,999 и не более 3 знаков после запятой");
        }

        // Одинаковые товары объединяются в одну строку. Итог проверяется повторно:
        // несколько строк по 999 999 999 не должны обходить ограничение количества.
        List<MovementLineRequest> merged;
        try
        {
            merged = request.Lines
                .GroupBy(x => x.ProductId)
                .Select(g => new MovementLineRequest(g.Key, g.Aggregate(0m, (sum, x) => checked(sum + x.Quantity))))
                .OrderBy(x => x.ProductId) // стабильный порядок обработки строк
                .ToList();
        }
        catch (OverflowException)
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Суммарное количество по товару слишком велико");
        }

        if (merged.Any(x => x.Quantity > MaxQuantity))
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Суммарное количество по одному товару не больше 999 999 999,999");
        }

        try
        {
            return await RegisterInTransactionAsync(request, merged, cancellationToken);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            // Взаимная блокировка или конфликт сериализации: транзакция уже откатилась, данные не изменены
            _logger.LogWarning(ex, "Конфликт конкурентного доступа при проведении документа {DocumentId}", request.DocumentId);
            return new MovementResult(false, "CONCURRENCY_CONFLICT", "Документ не проведён из-за одновременного изменения данных. Повторите операцию");
        }
    }

    private async Task<MovementResult> RegisterInTransactionAsync(MovementRequest request, List<MovementLineRequest> merged, CancellationToken cancellationToken)
    {
        await using var db = _factory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var documentId = request.DocumentId ?? Guid.NewGuid();
        if (await db.MovementDocuments.AnyAsync(x => x.Id == documentId, cancellationToken))
        {
            return new MovementResult(false, "DUPLICATE_DOCUMENT", "Документ с таким идентификатором уже проведён");
        }

        if (request.UserId is { } userId)
        {
            var active = await db.Users.Where(x => x.Id == userId).Select(x => (bool?)x.IsActive).FirstOrDefaultAsync(cancellationToken);
            if (active is null)
            {
                return new MovementResult(false, "USER_NOT_FOUND", "Пользователь не найден");
            }

            if (active == false)
            {
                return new MovementResult(false, "USER_INACTIVE", "Учётная запись пользователя отключена");
            }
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

        var ids = merged.Select(x => x.ProductId).ToArray();

        // Блокируем строки товаров в одном порядке (по Id): одновременные документы с пересекающимися
        // товарами выстраиваются в очередь, а смена ячейки товара (CatalogService) ждёт окончания проведения.
        await LockProductsAsync(db, ids, cancellationToken);

        var products = await db.Products.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.CellId })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (products.Count != ids.Length)
        {
            return new MovementResult(false, "PRODUCT_NOT_FOUND", "Товар не найден");
        }

        foreach (var line in merged)
        {
            var product = products[line.ProductId];
            if (request.Type == MovementType.Receipt)
            {
                // Товар без ячейки не попадёт на карту склада, поэтому приход на него запрещён
                if (product.CellId is null)
                {
                    return new MovementResult(false, "CELL_NOT_ASSIGNED", $"Товару не назначена ячейка хранения: {product.Name}");
                }

                var added = await db.StockBalances
                    .Where(x => x.ProductId == line.ProductId
                        && x.Product!.CellId != null
                        && x.Quantity + line.Quantity <= x.Product.Cell!.Capacity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity + line.Quantity), cancellationToken);
                if (added == 0)
                {
                    return new MovementResult(false, "CELL_OVERFLOW", $"Не помещается в ячейку: {product.Name}");
                }
            }
            else
            {
                // Зарезервированный товар не отгружается: доступно Quantity − Reserved
                var taken = await db.StockBalances
                    .Where(x => x.ProductId == line.ProductId && x.Quantity - x.Reserved >= line.Quantity)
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
            IsInventory = request.IsInventory,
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

    /// <summary>Блокирует строки товаров до конца текущей транзакции в стабильном порядке.</summary>
    internal static async Task LockProductsAsync(AppDbContext db, Guid[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM \"Products\" WHERE \"Id\" = ANY({0}) ORDER BY \"Id\" FOR UPDATE",
            [ids],
            cancellationToken);
    }

    public static bool IsValidQuantity(decimal quantity)
        => quantity > 0 && quantity <= MaxQuantity && decimal.Round(quantity, 3) == quantity;

    private static bool IsConcurrencyConflict(Exception ex)
    {
        var pg = ex as PostgresException ?? ex.InnerException as PostgresException;
        return pg?.SqlState is PostgresErrorCodes.DeadlockDetected
            or PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.LockNotAvailable;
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
                IsCancelled = x.CancelledAt != null,
                x.IsInventory,
                Lines = x.Lines.Select(l => new { l.Product!.Name, l.Product.Unit, l.Quantity }).ToList()
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => new JournalRow(
            x.Id,
            x.Number,
            x.Type,
            x.CreatedAt,
            x.Counterparty,
            x.User,
            x.Lines.Count switch
            {
                0 => string.Empty,
                1 => x.Lines[0].Name,
                _ => $"{x.Lines[0].Name} и ещё {x.Lines.Count - 1}"
            },
            x.Lines.Count,
            // Количество складывается только внутри одной единицы измерения: «5 шт; 2,5 кг»
            x.Lines.GroupBy(l => l.Unit)
                .OrderBy(g => g.Key)
                .Select(g => new UnitQuantity(g.Key, g.Sum(l => l.Quantity)))
                .ToList(),
            x.IsCancelled,
            x.IsInventory)).ToList();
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

    /// <summary>Полная карточка проведённого документа: шапка и все позиции.</summary>
    public async Task<DocumentDetails?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        await using var db = _factory.Create();
        var header = await db.MovementDocuments.AsNoTracking()
            .Where(x => x.Id == documentId)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Type,
                x.CreatedAt,
                User = x.User != null ? x.User.FullName : string.Empty,
                Counterparty = x.Counterparty != null ? x.Counterparty.Name : string.Empty,
                x.Comment,
                x.IsInventory,
                x.CancelledAt,
                x.CancelReason
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (header is null)
        {
            return null;
        }

        var lines = await GetDocumentLinesAsync(documentId, cancellationToken);
        return new DocumentDetails(header.Id, header.Number, header.Type, header.CreatedAt, header.User,
            header.Counterparty, header.Comment ?? string.Empty, lines,
            header.IsInventory, header.CancelledAt, header.CancelReason ?? string.Empty);
    }

    /// <summary>
    /// Отмена проведения документа: остатки возвращаются в состояние до документа, документ помечается отменённым
    /// и больше не учитывается в отчётах. Отменить приход можно, только если товар ещё не отгружен (хватает доступного остатка);
    /// отменить расход — если возвращаемый товар помещается в ячейку.
    /// </summary>
    public async Task<MovementResult> CancelAsync(Guid documentId, Guid? userId, string? reason, CancellationToken cancellationToken = default)
    {
        if (reason is { Length: > MaxCommentLength })
        {
            return new MovementResult(false, "COMMENT_TOO_LONG", $"Причина отмены не длиннее {MaxCommentLength} символов");
        }

        try
        {
            await using var db = _factory.Create();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            if (userId is { } id && !await db.Users.AnyAsync(x => x.Id == id && x.IsActive, cancellationToken))
            {
                return new MovementResult(false, "USER_INACTIVE", "Учётная запись пользователя отключена или не найдена");
            }

            var document = await db.MovementDocuments.Include(x => x.Lines)
                .FirstOrDefaultAsync(x => x.Id == documentId, cancellationToken);
            if (document is null)
            {
                return new MovementResult(false, "DOCUMENT_NOT_FOUND", "Документ не найден");
            }

            // Блокируем строку документа: две одновременные отмены не вернут остаток дважды
            await db.Database.ExecuteSqlRawAsync(
                "SELECT 1 FROM \"MovementDocuments\" WHERE \"Id\" = {0} FOR UPDATE", [documentId], cancellationToken);
            await db.Entry(document).ReloadAsync(cancellationToken);
            if (document.CancelledAt is not null)
            {
                return new MovementResult(false, "ALREADY_CANCELLED", "Документ уже отменён");
            }

            var lines = document.Lines.OrderBy(x => x.ProductId).ToList();
            await LockProductsAsync(db, lines.Select(x => x.ProductId).ToArray(), cancellationToken);

            foreach (var line in lines)
            {
                int changed;
                if (document.Type == MovementType.Receipt)
                {
                    changed = await db.StockBalances
                        .Where(x => x.ProductId == line.ProductId && x.Quantity - x.Reserved >= line.Quantity)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity - line.Quantity), cancellationToken);
                    if (changed == 0)
                    {
                        return new MovementResult(false, "INSUFFICIENT_STOCK", "Нельзя отменить приход: часть товара уже отгружена или зарезервирована");
                    }
                }
                else
                {
                    changed = await db.StockBalances
                        .Where(x => x.ProductId == line.ProductId
                            && x.Product!.CellId != null
                            && x.Quantity + line.Quantity <= x.Product.Cell!.Capacity)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantity, x => x.Quantity + line.Quantity), cancellationToken);
                    if (changed == 0)
                    {
                        return new MovementResult(false, "CELL_OVERFLOW", "Нельзя отменить расход: возвращаемый товар не помещается в ячейку");
                    }
                }
            }

            document.CancelledAt = DateTime.UtcNow;
            document.CancelledByUserId = userId;
            document.CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Отменён документ {Number} ({DocumentId}) пользователем {UserId}, причина: {Reason}",
                document.Number, document.Id, userId, document.CancelReason);
            return new MovementResult(true, null, "Проведение документа отменено", document.Id, document.Number);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            return new MovementResult(false, "CONCURRENCY_CONFLICT", "Отмена не выполнена из-за одновременного изменения данных. Повторите операцию");
        }
    }

    /// <summary>
    /// Инвентаризация товара: фактическое количество сравнивается с учётным, и разница проводится
    /// документом-корректировкой (приход при излишке, расход при недостаче) с признаком IsInventory.
    /// Если расхождения нет, документ не создаётся.
    /// </summary>
    public async Task<MovementResult> RegisterInventoryAsync(Guid productId, decimal actualQuantity, Guid? userId, string? comment, CancellationToken cancellationToken = default)
    {
        if (actualQuantity < 0 || actualQuantity > MaxQuantity || decimal.Round(actualQuantity, 3) != actualQuantity)
        {
            return new MovementResult(false, "INVALID_QUANTITY", "Фактическое количество: от 0 до 999 999 999,999, не более 3 знаков после запятой");
        }

        decimal booked;
        decimal reserved;
        await using (var db = _factory.Create())
        {
            var balance = await db.StockBalances.AsNoTracking()
                .Where(x => x.ProductId == productId)
                .Select(x => new { x.Quantity, x.Reserved })
                .FirstOrDefaultAsync(cancellationToken);
            if (balance is null)
            {
                return new MovementResult(false, "PRODUCT_NOT_FOUND", "Товар не найден");
            }

            booked = balance.Quantity;
            reserved = balance.Reserved;
        }

        if (actualQuantity == booked)
        {
            return new MovementResult(true, null, "Расхождений нет, корректировка не требуется");
        }

        if (actualQuantity < reserved)
        {
            return new MovementResult(false, "RESERVED_EXCEEDS_ACTUAL", $"Фактически меньше, чем зарезервировано ({reserved:0.###}). Сначала снимите резерв");
        }

        var type = actualQuantity > booked ? MovementType.Receipt : MovementType.Shipment;
        var text = $"Инвентаризация: учёт {booked:0.###}, факт {actualQuantity:0.###}" + (string.IsNullOrWhiteSpace(comment) ? string.Empty : $". {comment.Trim()}");
        if (text.Length > MaxCommentLength)
        {
            text = text[..MaxCommentLength];
        }

        // Остаток мог измениться между чтением и проведением — тогда корректировка будет неточной.
        // Проводим разницу от прочитанного учётного остатка и проверяем итог после проведения.
        var result = await RegisterAsync(new MovementRequest(type, null, userId, text,
            [new MovementLineRequest(productId, Math.Abs(actualQuantity - booked))], null, IsInventory: true), cancellationToken);
        if (result.Success && result.Balances is not null && result.Balances.TryGetValue(productId, out var after) && after != actualQuantity)
        {
            _logger.LogWarning("Инвентаризация товара {ProductId}: во время подсчёта прошло другое движение, итог {After} вместо {Actual}", productId, after, actualQuantity);
        }

        return result;
    }

    /// <summary>Резервирует товар под будущую отгрузку: зарезервированное количество не отгружается.</summary>
    public async Task<OperationResult> ReserveAsync(Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        if (!IsValidQuantity(quantity))
        {
            return new OperationResult(false, "Количество резерва больше нуля, не более 3 знаков после запятой");
        }

        await using var db = _factory.Create();
        var changed = await db.StockBalances
            .Where(x => x.ProductId == productId && x.Quantity - x.Reserved >= quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Reserved, x => x.Reserved + quantity), cancellationToken);
        if (changed == 0)
        {
            return await db.StockBalances.AnyAsync(x => x.ProductId == productId, cancellationToken)
                ? new OperationResult(false, "Недостаточно свободного остатка для резерва")
                : new OperationResult(false, "Товар не найден");
        }

        _logger.LogInformation("Резерв товара {ProductId}: +{Quantity}", productId, quantity);
        return new OperationResult(true, "Товар зарезервирован");
    }

    /// <summary>Снимает резерв (полностью или частично).</summary>
    public async Task<OperationResult> ReleaseReservationAsync(Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        if (!IsValidQuantity(quantity))
        {
            return new OperationResult(false, "Количество больше нуля, не более 3 знаков после запятой");
        }

        await using var db = _factory.Create();
        var changed = await db.StockBalances
            .Where(x => x.ProductId == productId && x.Reserved >= quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Reserved, x => x.Reserved - quantity), cancellationToken);
        if (changed == 0)
        {
            return new OperationResult(false, "Зарезервировано меньше, чем нужно снять, или товар не найден");
        }

        _logger.LogInformation("Резерв товара {ProductId}: −{Quantity}", productId, quantity);
        return new OperationResult(true, "Резерв снят");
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
