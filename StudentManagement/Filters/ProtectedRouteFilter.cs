using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.IdentityModel.Tokens;
using StudentManagement.Controllers;

namespace StudentManagement.Filters;

/// <summary>
/// [SRP] ProtectedRoute: Bộ lọc bảo vệ toàn bộ các route trong hệ thống.
/// Kiểm tra JWT Token từ Header (Authorization: Bearer ...) hoặc Cookie (jwt_token).
/// Nếu chưa đăng nhập hoặc Token không hợp lệ/hết hạn, tự động điều hướng về /Account/Login
/// (hoặc trả về 401 Unauthorized đối với API).
/// </summary>
public class ProtectedRouteFilter : IAuthorizationFilter
{
    private readonly IConfiguration _configuration;

    public ProtectedRouteFilter(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        // Bỏ qua các action/controller được đánh dấu [AllowAnonymous] (Login, Register, AccessDenied)
        var hasAllowAnonymous = context.ActionDescriptor.EndpointMetadata
            .OfType<IAllowAnonymous>()
            .Any();

        if (hasAllowAnonymous)
        {
            return;
        }

        var token = ExtractJwtToken(context.HttpContext.Request);
        if (string.IsNullOrWhiteSpace(token) || !IsTokenValid(token))
        {
            // Xóa cookie cũ nếu token hết hạn hoặc không hợp lệ
            if (context.HttpContext.Request.Cookies.ContainsKey(AccountController.JwtCookieName))
            {
                context.HttpContext.Response.Cookies.Delete(AccountController.JwtCookieName);
            }

            if (context.HttpContext.Request.Path.StartsWithSegments("/api"))
            {
                context.Result = new UnauthorizedObjectResult(new
                {
                    message = "Truy cập bị từ chối. Vui lòng đăng nhập để lấy JWT Token hợp lệ."
                });
                return;
            }

            var returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString;
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl });
        }
    }

    private static string? ExtractJwtToken(HttpRequest request)
    {
        var authHeader = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return authHeader["Bearer ".Length..].Trim();
        }

        if (request.Cookies.TryGetValue(AccountController.JwtCookieName, out var cookieToken))
        {
            return cookieToken;
        }

        return null;
    }

    private bool IsTokenValid(string token)
    {
        try
        {
            var jwtSection = _configuration.GetSection("Jwt");
            var key = jwtSection["Key"] ?? string.Empty;
            var issuer = jwtSection["Issuer"] ?? "StudentManagement.MVC";
            var audience = jwtSection["Audience"] ?? "StudentManagement.Clients";

            var tokenHandler = new JwtSecurityTokenHandler();
            tokenHandler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = issuer,
                ValidAudience = audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                ClockSkew = TimeSpan.Zero
            }, out _);

            return true;
        }
        catch
        {
            return false;
        }
    }
}
