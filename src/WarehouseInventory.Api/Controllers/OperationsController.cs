using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Api.Controllers;

public record CancelDocumentRequest(string? Reason);

public record InventoryRequest(Guid ItemId, decimal ActualQuantity, string? Comment);

public record ReservationRequest(Guid ItemId, decimal Quantity);

/// <summary>Отмена проведения, инвентаризация и резервирование.</summary>
[ApiController]
[Authorize(Roles = "Administrator,Storekeeper")]
[Route("api")]
public class OperationsController : ControllerBase
{
    private readonly MovementService _movements;

    public OperationsController(MovementService movements)
    {
        _movements = movements;
    }

    /// <summary>Отмена проведения документа — только администратор.</summary>
    [Authorize(Roles = "Administrator")]
    [HttpPost("movements/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelDocumentRequest? request)
    {
        var result = await _movements.CancelAsync(id, CurrentUserId(), request?.Reason, HttpContext.RequestAborted);
        return ToResponse(result);
    }

    /// <summary>Инвентаризация: фактическое количество товара, разница проводится корректировкой.</summary>
    [HttpPost("inventory")]
    public async Task<IActionResult> Inventory([FromBody] InventoryRequest request)
    {
        var result = await _movements.RegisterInventoryAsync(request.ItemId, request.ActualQuantity, CurrentUserId(), request.Comment, HttpContext.RequestAborted);
        return ToResponse(result);
    }

    [HttpPost("reservations")]
    public async Task<IActionResult> Reserve([FromBody] ReservationRequest request)
    {
        var result = await _movements.ReserveAsync(request.ItemId, request.Quantity, HttpContext.RequestAborted);
        return result.Success ? Ok(new { message = result.Message }) : BadRequest(new { message = result.Message, error = "RESERVATION_FAILED" });
    }

    [HttpPost("reservations/release")]
    public async Task<IActionResult> Release([FromBody] ReservationRequest request)
    {
        var result = await _movements.ReleaseReservationAsync(request.ItemId, request.Quantity, HttpContext.RequestAborted);
        return result.Success ? Ok(new { message = result.Message }) : BadRequest(new { message = result.Message, error = "RELEASE_FAILED" });
    }

    private Guid? CurrentUserId()
        => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private IActionResult ToResponse(MovementResult result)
    {
        if (result.Success)
        {
            return Ok(new { message = result.Message, documentId = result.DocumentId, documentNumber = result.Number });
        }

        var body = new { message = result.Message, error = result.ErrorCode };
        return result.ErrorCode switch
        {
            "DOCUMENT_NOT_FOUND" or "PRODUCT_NOT_FOUND" => NotFound(body),
            "ALREADY_CANCELLED" or "CONCURRENCY_CONFLICT" => Conflict(body),
            "USER_INACTIVE" or "USER_NOT_FOUND" => StatusCode(StatusCodes.Status403Forbidden, body),
            _ => BadRequest(body)
        };
    }
}
