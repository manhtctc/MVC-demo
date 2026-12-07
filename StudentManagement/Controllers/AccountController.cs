using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Auth;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP & DIP] Quản lý Đăng nhập, Đăng ký, Đăng xuất trên giao diện MVC.
/// Lưu JWT Token vào HttpOnly Cookie để trình duyệt tự động xác thực khi gọi các trang [Authorize].
/// </summary>
public class AccountController : Controller
{
    public const string JwtCookieName = "jwt_token";
    private readonly IAuthService _authService;
    private readonly IFirebaseAuthVerifier _firebaseVerifier;

    public AccountController(IAuthService authService, IFirebaseAuthVerifier firebaseVerifier)
    {
        _authService = authService;
        _firebaseVerifier = firebaseVerifier;
    }

    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        PopulateFirebaseViewBag(returnUrl);
        return View(new LoginRequest());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginRequest request, string? returnUrl = null)
    {
        if (!ModelState.IsValid)
        {
            PopulateFirebaseViewBag(returnUrl);
            return View(request);
        }

        var (success, errorMessage, response) = await _authService.LoginAsync(request);
        if (!success || response == null)
        {
            ModelState.AddModelError(string.Empty, errorMessage ?? "Đăng nhập thất bại.");
            PopulateFirebaseViewBag(returnUrl);
            return View(request);
        }

        SetJwtCookie(response.Token, response.Expiration);
        bool isGmailStudent = response.Role == UserRoles.Student && StudentAccountMail.IsGmailAddress(response.Email, out _);
        TempData["SuccessMessage"] = isGmailStudent
            ? $"Đăng nhập thành công! Xin chào {response.FullName}. Ban Quản trị TCM.EDU đã phát hành thư thông báo về Gmail {response.Email}."
            : $"Đăng nhập thành công! Xin chào {response.FullName} ({response.Role}).";
        TempData["JwtToken"] = response.Token;

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    /// <summary>
    /// Đăng nhập Google qua Firebase Auth — CHỈ dành cho Sinh viên.
    /// Xác thực Firebase ID Token phía server và cấp JWT Cookie chuẩn của hệ thống.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FirebaseGoogleLogin([FromBody] FirebaseGoogleLoginRequest? payload)
    {
        if (payload == null || string.IsNullOrWhiteSpace(payload.IdToken))
        {
            return BadRequest(new { success = false, errorMessage = "Không nhận được mã xác thực Google (Firebase ID Token)." });
        }

        var (verified, verifyError, fbUser) = await _firebaseVerifier.VerifyIdTokenAsync(payload.IdToken);
        if (!verified || fbUser == null)
        {
            return BadRequest(new { success = false, errorMessage = verifyError ?? "Xác thực Google thất bại." });
        }

        var (success, authError, response) = await _authService.LoginWithGoogleStudentAsync(fbUser.Email, fbUser.FullName);
        if (!success || response == null)
        {
            return BadRequest(new { success = false, errorMessage = authError ?? "Không thể đăng nhập bằng Google." });
        }

        SetJwtCookie(response.Token, response.Expiration);
        TempData["SuccessMessage"] = StudentAccountMail.IsGmailAddress(response.Email, out _)
            ? $"Đăng nhập Google thành công! Xin chào {response.FullName}. Thư thông báo từ Ban Quản trị TCM.EDU đã được gửi về Gmail {response.Email}."
            : $"Đăng nhập Google thành công! Xin chào {response.FullName} ({response.Role}).";

        var redirectUrl = (!string.IsNullOrEmpty(payload.ReturnUrl) && Url.IsLocalUrl(payload.ReturnUrl))
            ? payload.ReturnUrl
            : Url.Action("Index", "Home")!;

        return Ok(new { success = true, redirectUrl });
    }

    private void PopulateFirebaseViewBag(string? returnUrl)
    {
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.IsFirebaseConfigured = _firebaseVerifier.IsConfigured;
        ViewBag.FirebaseOptions = _firebaseVerifier.Options;
    }

    [AllowAnonymous]
    public IActionResult Register()
    {
        return View(new RegisterRequest());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var (success, errorMessage, response) = await _authService.RegisterAsync(request);
        if (!success || response == null)
        {
            ModelState.AddModelError(string.Empty, errorMessage ?? "Đăng ký thất bại.");
            return View(request);
        }

        SetJwtCookie(response.Token, response.Expiration);
        TempData["SuccessMessage"] = response.Role == UserRoles.Student && StudentAccountMail.IsGmailAddress(response.Email, out _)
            ? $"Đăng ký tài khoản '{response.Username}' thành công! Thư chào mừng & xác nhận từ Ban Quản trị TCM.EDU đã được phát hành về Gmail {response.Email}."
            : $"Đăng ký tài khoản '{response.Username}' ({response.Role}) thành công!";
        TempData["JwtToken"] = response.Token;

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(JwtCookieName);
        TempData["SuccessMessage"] = "Bạn đã đăng xuất khỏi hệ thống.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private void SetJwtCookie(string token, DateTime expiration)
    {
        Response.Cookies.Append(JwtCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Expires = expiration
        });
    }
}
