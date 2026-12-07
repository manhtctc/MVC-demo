using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Auth;

namespace StudentManagement.Controllers.Api;

/// <summary>
/// API xác thực trả về JWT Token cho client (Postman, SPA, Mobile).
/// </summary>
[Route("api/auth")]
[ApiController]
public class AuthApiController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthApiController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>
    /// Đăng ký tài khoản mới (Admin, Instructor, Student) và trả về JWT Token.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var (success, errorMessage, response) = await _authService.RegisterAsync(request);
        if (!success || response == null)
        {
            return BadRequest(new { message = errorMessage });
        }

        return Ok(response);
    }

    /// <summary>
    /// Đăng nhập và trả về JWT Token.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var (success, errorMessage, response) = await _authService.LoginAsync(request);
        if (!success || response == null)
        {
            return Unauthorized(new { message = errorMessage });
        }

        return Ok(response);
    }

    /// <summary>
    /// Kiểm tra thông tin người dùng hiện tại từ JWT Token (Header: Authorization: Bearer &lt;token&gt;).
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        return Ok(new
        {
            id = User.FindFirstValue(ClaimTypes.NameIdentifier),
            username = User.Identity?.Name,
            email = User.FindFirstValue(ClaimTypes.Email),
            fullName = User.FindFirstValue("FullName"),
            role = User.FindFirstValue(ClaimTypes.Role)
        });
    }
}
