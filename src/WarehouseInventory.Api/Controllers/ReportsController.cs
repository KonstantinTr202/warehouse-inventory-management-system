using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Api.Controllers;

/// <summary>Отчёты доступны только администратору — так же, как в WPF-клиенте.</summary>
[ApiController]
[Authorize(Roles = "Administrator")]
[Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly ReportService _reports;

    public ReportsController(ReportService reports)
    {
        _reports = reports;
    }

    /// <summary>Оборотная ведомость за период (даты включительно, UTC).</summary>
    [HttpGet("turnover")]
    public async Task<IActionResult> Turnover([FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        if (from == default || to == default || from.Date > to.Date || (to.Date - from.Date).TotalDays > 366)
        {
            return BadRequest(new { message = "Укажите период from..to не длиннее 366 дней", error = "INVALID_PERIOD" });
        }

        var rows = await _reports.GetTurnoverAsync(from, to, HttpContext.RequestAborted);
        return Ok(rows.Select(x => new
        {
            sku = x.Sku,
            name = x.Name,
            unit = x.Unit,
            opening = x.Opening,
            receipts = x.Receipts,
            shipments = x.Shipments,
            closing = x.Balance
        }));
    }
}
