using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseInventory.Contracts;

namespace WarehouseInventory.Api.Controllers;

[ApiController]
[Authorize(Roles = "Administrator,Storekeeper")]
[Route("api/[controller]")]
public class MovementController : ControllerBase
{
    private readonly IStockUpdateService _stockService;

    public MovementController(IStockUpdateService stockService)
    {
        _stockService = stockService;
    }

    [HttpPost("receipt")]
    public async Task<IActionResult> RegisterReceipt([FromBody] AddStockRequest request)
    {
        var result = await _stockService.AddStockAsync(request, CurrentUserId(), HttpContext.RequestAborted);

        if (!result.Success)
        {
            return StatusFor(result.ErrorCode, new { message = "Оприходование невозможно", error = result.ErrorCode, currentBalance = result.NewBalance });
        }

        return Ok(new { message = "Оприходование успешно проведено", newBalance = result.NewBalance, documentNumber = result.DocumentNumber });
    }

    [HttpPost("shipment")]
    public async Task<IActionResult> RegisterShipment([FromBody] DeductStockRequest request)
    {
        var result = await _stockService.DeductStockAsync(request, CurrentUserId(), HttpContext.RequestAborted);

        if (!result.Success)
        {
            return StatusFor(result.ErrorCode, new { message = "Отгрузка невозможна", error = result.ErrorCode, currentBalance = result.NewBalance });
        }

        return Ok(new { message = "Отгрузка успешно проведена", newBalance = result.NewBalance, documentNumber = result.DocumentNumber });
    }

    /// <summary>Идентификатор пользователя из JWT (claim NameIdentifier): попадает в складской документ.</summary>
    private Guid? CurrentUserId()
        => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private ObjectResult StatusFor(string? code, object body) => code switch
    {
        "PRODUCT_NOT_FOUND" or "COUNTERPARTY_NOT_FOUND" => NotFound(body),
        "DUPLICATE_DOCUMENT" or "CONCURRENCY_CONFLICT" => Conflict(body),
        "USER_INACTIVE" or "USER_NOT_FOUND" => StatusCode(StatusCodes.Status403Forbidden, body),
        _ => BadRequest(body)
    };
}
