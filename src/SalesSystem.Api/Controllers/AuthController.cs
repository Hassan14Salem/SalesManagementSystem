using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Auth;
using SalesSystem.Contracts.Auth;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct) =>
        (await authService.LoginAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct) =>
        (await authService.RefreshAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken ct) =>
        (await authService.LogoutAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        (await authService.GetCurrentUserAsync(ct)).ToActionResult(HttpContext);
}
