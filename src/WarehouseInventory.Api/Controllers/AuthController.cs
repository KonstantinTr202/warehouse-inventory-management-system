using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseInventory.Api.Auth;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Api.Controllers;

public record LoginRequest(string Login, string Password);

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly TokenService _tokens;

    public AuthController(AuthService auth, TokenService tokens)
    {
        _auth = auth;
        _tokens = tokens;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var user = await _auth.LoginAsync(request.Login, request.Password, HttpContext.RequestAborted);
        if (user is null)
        {
            return Unauthorized(new { message = "Неверный логин или пароль" });
        }

        var (token, expiresAt) = _tokens.Create(user);
        return Ok(new { token, expiresAt, role = user.Role.ToString() });
    }
}
