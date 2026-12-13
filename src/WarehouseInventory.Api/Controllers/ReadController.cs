using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Api.Controllers;

/// <summary>
/// Методы чтения из первоначального проектирования (этап 1, раздел 10):
/// каталог, остатки, история движений, контрагенты. Доступны обеим ролям.
/// </summary>
[ApiController]
[Authorize(Roles = "Administrator,Storekeeper")]
[Route("api")]
public class ReadController : ControllerBase
{
    private readonly CatalogService _catalog;
    private readonly MovementService _movements;
    private readonly CounterpartyService _counterparties;

    public ReadController(CatalogService catalog, MovementService movements, CounterpartyService counterparties)
    {
        _catalog = catalog;
        _movements = movements;
        _counterparties = counterparties;
    }

    /// <summary>Каталог товаров, необязательный поиск по названию или артикулу.</summary>
    [HttpGet("items")]
    public async Task<IActionResult> Items([FromQuery] string? search)
    {
        var rows = await _catalog.GetProductsAsync(search, HttpContext.RequestAborted);
        return Ok(rows.Select(x => new
        {
            id = x.Id,
            sku = x.Sku,
            name = x.Name,
            category = x.CategoryName,
            unit = x.Unit,
            barcode = x.Barcode,
            minQuantity = x.MinQuantity
        }));
    }

    /// <summary>Текущие остатки с ячейкой хранения и статусом.</summary>
    [HttpGet("stock")]
    public async Task<IActionResult> Stock()
    {
        var rows = await _catalog.GetProductsAsync(null, HttpContext.RequestAborted);
        return Ok(rows.Select(x => new
        {
            itemId = x.Id,
            sku = x.Sku,
            unit = x.Unit,
            cell = x.CellCode,
            quantity = x.Quantity,
            reserved = x.Reserved,
            available = x.Available,
            capacity = x.Capacity,
            status = x.Status.ToString()
        }));
    }

    /// <summary>История движений. type = Receipt | Shipment, take — не больше 500.</summary>
    [HttpGet("movements/history")]
    public async Task<IActionResult> History([FromQuery] MovementType? type, [FromQuery] int take = 100)
    {
        if (take is < 1 or > 500)
        {
            return BadRequest(new { message = "take от 1 до 500", error = "INVALID_TAKE" });
        }

        var rows = await _movements.GetJournalAsync(type, take, HttpContext.RequestAborted);
        return Ok(rows.Select(x => new
        {
            id = x.Id,
            number = x.Number,
            type = x.Type.ToString(),
            createdAt = x.CreatedAt,
            counterparty = x.CounterpartyName,
            user = x.UserName,
            lineCount = x.LineCount,
            isCancelled = x.IsCancelled,
            isInventory = x.IsInventory,
            totals = x.Totals.Select(t => new { unit = t.Unit, quantity = t.Quantity })
        }));
    }

    /// <summary>Полный состав проведённого документа.</summary>
    [HttpGet("movements/{id:guid}")]
    public async Task<IActionResult> Document(Guid id)
    {
        var document = await _movements.GetDocumentAsync(id, HttpContext.RequestAborted);
        return document is null
            ? NotFound(new { message = "Документ не найден", error = "DOCUMENT_NOT_FOUND" })
            : Ok(document);
    }

    /// <summary>Справочник контрагентов.</summary>
    [HttpGet("counterparties")]
    public async Task<IActionResult> Counterparties()
    {
        var rows = await _counterparties.GetAllAsync(cancellationToken: HttpContext.RequestAborted);
        return Ok(rows.Select(x => new { id = x.Id, name = x.Name, kind = x.Kind.ToString(), phone = x.Phone }));
    }
}
