using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// Controller quản lý Giảng viên.
/// Phân quyền: Chỉ Admin mới có quyền truy cập quản lý Giảng viên.
/// </summary>
[Authorize(Roles = UserRoles.Admin)]
public class InstructorsController : Controller
{
    private readonly IInstructorService _instructorService;

    public InstructorsController(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public async Task<IActionResult> Index()
    {
        var instructors = await _instructorService.GetAllInstructorsAsync();
        return View(instructors);
    }

    public async Task<IActionResult> Details(int id)
    {
        var instructor = await _instructorService.GetInstructorDetailsAsync(id);
        if (instructor == null) return NotFound();

        return View(instructor);
    }

    [Authorize(Roles = UserRoles.Admin)]
    public IActionResult Create()
    {
        return View(new Instructor());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Create(Instructor instructor)
    {
        if (!ModelState.IsValid) return View(instructor);

        var (success, errorMessage) = await _instructorService.CreateInstructorAsync(instructor);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            return View(instructor);
        }

        TempData["SuccessMessage"] = "Thêm giảng viên mới thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var instructor = await _instructorService.GetInstructorByIdAsync(id);
        if (instructor == null) return NotFound();

        return View(instructor);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id, Instructor instructor)
    {
        if (id != instructor.Id) return BadRequest();
        if (!ModelState.IsValid) return View(instructor);

        var (success, errorMessage) = await _instructorService.UpdateInstructorAsync(instructor);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            return View(instructor);
        }

        TempData["SuccessMessage"] = "Cập nhật thông tin giảng viên thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var instructor = await _instructorService.GetInstructorDetailsAsync(id);
        if (instructor == null) return NotFound();

        return View(instructor);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _instructorService.DeleteInstructorAsync(id);
        TempData["SuccessMessage"] = "Đã xóa giảng viên.";
        return RedirectToAction(nameof(Index));
    }
}
