using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Repositories.Csv;
using StudentManagement.Services.Grading;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// Controller quản lý Sinh viên.
/// Phân quyền:
/// - Admin: Toàn quyền Xem / Thêm / Sửa / Xóa.
/// - Instructor (Teacher): Được xem danh sách và chi tiết sinh viên.
/// - Student: Không được xem danh sách sinh viên khác; chỉ được xem hồ sơ &amp; bảng điểm của chính mình.
/// </summary>
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor},{UserRoles.Student}")]
public class StudentsController : Controller
{
    private readonly IStudentService _studentService;
    private readonly IGradeClassifier _gradeClassifier;

    public StudentsController(IStudentService studentService, IGradeClassifier gradeClassifier)
    {
        _studentService = studentService;
        _gradeClassifier = gradeClassifier;
    }

    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor}")]
    public async Task<IActionResult> Index()
    {
        var students = await _studentService.GetAllStudentsAsync();
        return View(students);
    }

    public async Task<IActionResult> Details(int id)
    {
        var student = await _studentService.GetStudentDetailsAsync(id);
        if (student == null) return NotFound();

        if (User.IsInRole(UserRoles.Student))
        {
            var myEmail = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            if (!student.Email.Equals(myEmail, StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("AccessDenied", "Account");
            }
        }

        ViewBag.GradeClassifier = _gradeClassifier;
        return View(student);
    }

    /// <summary>
    /// Lối tắt mở thẳng Bảng điểm học tập của chính sinh viên đang đăng nhập (/Students/MyTranscript).
    /// </summary>
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> MyTranscript()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var allStudents = await _studentService.GetAllStudentsAsync();
        var matched = allStudents.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(email) &&
            s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        if (matched == null)
        {
            TempData["ErrorMessage"] = "Tài khoản chưa có hồ sơ sinh viên để hiển thị bảng điểm.";
            return RedirectToAction("Index", "Home");
        }

        return RedirectToAction(nameof(Details), new { id = matched.Id });
    }

    /// <summary>
    /// Xuất Bảng điểm học tập (Grade Transcript) ra file Excel/CSV chuẩn UTF-8 BOM.
    /// Sinh viên chỉ được xuất bảng điểm của chính mình; Admin và Giảng viên được xuất mọi sinh viên.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ExportTranscript(int id)
    {
        var student = await _studentService.GetStudentDetailsAsync(id);
        if (student == null) return NotFound();

        if (User.IsInRole(UserRoles.Student))
        {
            var myEmail = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            if (!student.Email.Equals(myEmail, StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("AccessDenied", "Account");
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine(CsvHelper.ToCsvLine(
            "No", "Term", "Semester", "Subject Code", "Replaced Subject",
            "Subject Name", "Credit", "Grade (Number)", "Grade (Letter)", "Status"));

        var ordered = student.Enrollments
            .Where(e => e.Status != EnrollmentStatus.Rejected)
            .OrderBy(e => e.EnrollmentDate)
            .ThenBy(e => e.Course?.CourseCode)
            .ToList();

        int no = 1;
        foreach (var e in ordered)
        {
            var sem = FormatSemester(e.EnrollmentDate);
            var letter = ToLetterGrade(e.Grade);
            var status = e.Status == EnrollmentStatus.Pending
                ? "Pending Approval"
                : (!e.Grade.HasValue ? "Studying" : (e.Grade.Value >= 5.0m ? "Passed" : "Not Passed"));

            sb.AppendLine(CsvHelper.ToCsvLine(
                no.ToString(),
                "1",
                sem,
                e.Course?.CourseCode ?? "",
                "",
                e.Course?.Title ?? "",
                (e.Course?.Credits ?? 0).ToString(),
                e.Grade.HasValue ? e.Grade.Value.ToString("0.0") : "",
                letter,
                status));
            no++;
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"GradeTranscript_{student.StudentCode}_{DateTime.Now:yyyyMMdd}.csv");
    }

    private static string FormatSemester(DateTime dt) => dt.Month switch
    {
        >= 1 and <= 4 => $"Spring {dt.Year}",
        >= 5 and <= 8 => $"Summer {dt.Year}",
        _ => $"Fall {dt.Year}"
    };

    private static string ToLetterGrade(decimal? grade)
    {
        if (!grade.HasValue) return "";
        if (grade.Value >= 8.5m) return "D";
        if (grade.Value >= 7.0m) return "M";
        if (grade.Value >= 5.0m) return "P";
        return "F";
    }

    [Authorize(Roles = UserRoles.Admin)]
    public IActionResult Create()
    {
        return View(new Student());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Create(Student student)
    {
        if (!ModelState.IsValid) return View(student);

        var (success, errorMessage) = await _studentService.CreateStudentAsync(student);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            return View(student);
        }

        TempData["SuccessMessage"] = "Thêm sinh viên mới thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var student = await _studentService.GetStudentByIdAsync(id);
        if (student == null) return NotFound();

        return View(student);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id, Student student)
    {
        if (id != student.Id) return BadRequest();
        if (!ModelState.IsValid) return View(student);

        var (success, errorMessage) = await _studentService.UpdateStudentAsync(student);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            return View(student);
        }

        TempData["SuccessMessage"] = "Cập nhật thông tin sinh viên thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var student = await _studentService.GetStudentDetailsAsync(id);
        if (student == null) return NotFound();

        return View(student);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _studentService.DeleteStudentAsync(id);
        TempData["SuccessMessage"] = "Đã xóa sinh viên.";
        return RedirectToAction(nameof(Index));
    }
}
