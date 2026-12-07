using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Auth;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP & DIP] Chỉ dành cho Admin quản lý danh sách tài khoản và phân quyền Role (Admin / Instructor / Student).
/// </summary>
[Authorize(Roles = UserRoles.Admin)]
public class UsersController : Controller
{
    private readonly IUserRepository _userRepository;
    private readonly IAuthService _authService;

    public UsersController(IUserRepository userRepository, IAuthService authService)
    {
        _userRepository = userRepository;
        _authService = authService;
    }

    public async Task<IActionResult> Index()
    {
        var users = await _userRepository.GetAllAsync();
        return View(users);
    }

    public IActionResult Create()
    {
        return View(new RegisterRequest { Role = UserRoles.Student });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var (success, errorMessage, response) = await _authService.RegisterAsync(request);
        if (!success || response == null)
        {
            ModelState.AddModelError(string.Empty, errorMessage ?? "Tạo tài khoản thất bại.");
            return View(request);
        }

        TempData["SuccessMessage"] = $"Admin đã tạo tài khoản '{response.Username}' với Role '{response.Role}' thành công!";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateRole(int id, string role)
    {
        if (!UserRoles.All.Contains(role))
        {
            TempData["ErrorMessage"] = "Role không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy tài khoản.";
            return RedirectToAction(nameof(Index));
        }

        user.Role = role;
        await _userRepository.UpdateAsync(user);
        TempData["SuccessMessage"] = $"Đã cập nhật Role cho '{user.Username}' thành '{role}'.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user != null && user.Username.Equals(User.Identity?.Name, StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] = "Không thể tự xóa tài khoản Admin đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        await _userRepository.DeleteAsync(id);
        TempData["SuccessMessage"] = "Đã xóa tài khoản.";
        return RedirectToAction(nameof(Index));
    }
}
