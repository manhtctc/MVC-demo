using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [Student Only] Hộp thư Thông báo &amp; Thư điện tử chính thức trên Cổng Sinh viên.
/// Sinh viên nhận ngay thông báo từ Admin và kết quả đăng ký học phần mà không phụ thuộc Gmail SMTP.
/// </summary>
[Authorize(Roles = UserRoles.Student)]
public class StudentNotificationsController : Controller
{
    private readonly StudentAccountMail _mail;
    private readonly IStudentService _studentService;

    public StudentNotificationsController(StudentAccountMail mail, IStudentService studentService)
    {
        _mail = mail;
        _studentService = studentService;
    }

    public async Task<IActionResult> Index(string? filter = "all")
    {
        var (email, student) = await ResolveCurrentStudentAsync();
        var allRecords = _mail.GetRecordsForStudent(email, student?.StudentCode);

        var activeFilter = (filter ?? "all").Trim().ToLowerInvariant();
        IReadOnlyList<StudentMailRecord> filtered = activeFilter switch
        {
            "unread" => allRecords.Where(r => !r.IsReadByStudent).ToList(),
            "course" => allRecords.Where(r =>
                r.EventType == StudentMailEventType.EnrollmentApproved ||
                r.EventType == StudentMailEventType.EnrollmentRejected).ToList(),
            "admin" => allRecords.Where(r => r.EventType == StudentMailEventType.CustomAdminNotice).ToList(),
            _ => allRecords
        };

        var vm = new StudentInboxViewModel
        {
            StudentName = student?.FullName ?? User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Sinh viên",
            StudentCode = student?.StudentCode ?? "SV",
            Email = email,
            ActiveFilter = activeFilter,
            AllRecords = allRecords,
            FilteredRecords = filtered
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Preview(int id)
    {
        var record = _mail.GetRecordById(id);
        if (record == null) return NotFound("Không tìm thấy thông báo này.");

        var (email, student) = await ResolveCurrentStudentAsync();
        if (!_mail.IsRecordOwnedByStudent(record, email, student?.StudentCode))
        {
            return Forbid();
        }

        _mail.MarkAsReadByStudent(id, email, student?.StudentCode);
        var html = _mail.RenderLetterHtml(record);
        return Content(html, "text/html; charset=utf-8");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id, string? returnFilter = "all")
    {
        var (email, student) = await ResolveCurrentStudentAsync();
        _mail.MarkAsReadByStudent(id, email, student?.StudentCode);
        return RedirectToAction(nameof(Index), new { filter = returnFilter });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var (email, student) = await ResolveCurrentStudentAsync();
        int updated = _mail.MarkAllAsReadByStudent(email, student?.StudentCode);
        TempData["SuccessMessage"] = updated > 0
            ? $"Đã đánh dấu đã đọc {updated} thông báo."
            : "Tất cả thông báo đều đã được đọc.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<(string Email, Student? Student)> ResolveCurrentStudentAsync()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email))
        {
            return (string.Empty, null);
        }

        var allStudents = await _studentService.GetAllStudentsAsync();
        var matched = allStudents.FirstOrDefault(s =>
            s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        return (email, matched);
    }
}
