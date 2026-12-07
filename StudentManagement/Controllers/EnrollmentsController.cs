using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP &amp; DIP] Quản lý trang "Đăng ký khóa học cho người mới" (/Enrollments)
/// và trang "Thông báo &amp; Xác nhận đăng ký" dành riêng cho Admin (/Enrollments/Approvals).
/// </summary>
[Authorize]
public class EnrollmentsController : Controller
{
    private readonly ICourseService _courseService;
    private readonly IStudentService _studentService;
    private readonly IEnrollmentService _enrollmentService;
    private readonly INotificationRepository _notificationRepository;
    private readonly StudentAccountMail _studentMail;

    public EnrollmentsController(
        ICourseService courseService,
        IStudentService studentService,
        IEnrollmentService enrollmentService,
        INotificationRepository notificationRepository,
        StudentAccountMail studentMail)
    {
        _courseService = courseService;
        _studentService = studentService;
        _enrollmentService = enrollmentService;
        _notificationRepository = notificationRepository;
        _studentMail = studentMail;
    }

    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> Index()
    {
        var vm = await BuildViewModelAsync();
        return View(vm);
    }

    /// <summary>
    /// [Admin Only] Trang xem thông báo và Xác nhận / Từ chối các yêu cầu đăng ký khóa học từ Student.
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Approvals()
    {
        var allEnrollments = (await _enrollmentService.GetAllEnrollmentsAsync()).ToList();
        var notifications = (await _notificationRepository.GetByRoleAsync(UserRoles.Admin)).ToList();

        var vm = new AdminApprovalsViewModel
        {
            PendingEnrollments = allEnrollments.Where(e => e.Status == EnrollmentStatus.Pending).ToList(),
            ProcessedEnrollments = allEnrollments.Where(e => e.Status != EnrollmentStatus.Pending).ToList(),
            Notifications = notifications
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ApproveEnrollment(int enrollmentId)
    {
        var (success, errorMessage) = await _enrollmentService.ApproveEnrollmentAsync(enrollmentId);
        if (success)
        {
            var enrollment = (await _enrollmentService.GetAllEnrollmentsAsync()).FirstOrDefault(e => e.Id == enrollmentId);
            if (enrollment != null)
            {
                var student = enrollment.Student ?? await _studentService.GetStudentByIdAsync(enrollment.StudentId);
                var course = enrollment.Course ?? await _courseService.GetCourseByIdAsync(enrollment.CourseId);
                if (student != null && course != null)
                {
                    await _studentMail.QueueEnrollmentApprovedLetterAsync(student, course);
                }
            }
        }

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = success
            ? "Admin đã XÁC NHẬN đăng ký khóa học và gửi ngay thông báo xác nhận vào Hộp thư Cổng Sinh viên (kèm Gmail nếu đã bật SMTP)!"
            : errorMessage;

        return RedirectToAction(nameof(Approvals));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> RejectEnrollment(int enrollmentId)
    {
        var enrollmentBefore = (await _enrollmentService.GetAllEnrollmentsAsync()).FirstOrDefault(e => e.Id == enrollmentId);
        var (success, errorMessage) = await _enrollmentService.RejectEnrollmentAsync(enrollmentId);
        if (success && enrollmentBefore != null)
        {
            var student = enrollmentBefore.Student ?? await _studentService.GetStudentByIdAsync(enrollmentBefore.StudentId);
            var course = enrollmentBefore.Course ?? await _courseService.GetCourseByIdAsync(enrollmentBefore.CourseId);
            if (student != null && course != null)
            {
                await _studentMail.QueueEnrollmentRejectedLetterAsync(student, course);
            }
        }

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = success
            ? "Admin đã TỪ CHỐI yêu cầu đăng ký khóa học và gửi thông báo phản hồi tới Hộp thư Sinh viên."
            : errorMessage;

        return RedirectToAction(nameof(Approvals));
    }

    /// <summary>
    /// Đăng ký khóa học:
    /// - Tài khoản Student: Chỉ được đăng ký cho chính mình, tự động xác nhận nếu lớp còn chỗ.
    /// - Tài khoản Admin: Toàn quyền đăng ký cho người mới hoặc sinh viên bất kỳ (Approved ngay lập tức).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> RegisterNewStudentCourse([Bind(Prefix = "Form")] NewStudentEnrollmentInput input)
    {
        bool isAdmin = User.IsInRole(UserRoles.Admin);

        // Hạn chế của tài khoản Student: chỉ được dùng Email của chính tài khoản đang đăng nhập
        if (!isAdmin)
        {
            var userEmail = User.FindFirstValue(ClaimTypes.Email);
            if (!string.IsNullOrWhiteSpace(userEmail) &&
                !input.Email.Trim().Equals(userEmail, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError("Form.Email", $"Tài khoản Student chỉ được phép đăng ký khóa học bằng Email của chính mình ({userEmail}).");
            }
        }

        if (!ModelState.IsValid)
        {
            var invalidVm = await BuildViewModelAsync(input);
            return View(nameof(Index), invalidVm);
        }

        var normalizedEmail = input.Email.Trim();
        var allStudents = (await _studentService.GetAllStudentsAsync()).ToList();
        var existingStudent = allStudents.FirstOrDefault(s =>
            s.Email.Equals(normalizedEmail, StringComparison.OrdinalIgnoreCase));

        int studentId;
        string studentCodeLabel;

        if (existingStudent == null)
        {
            int nextNum = allStudents.Count + 1;
            string code;
            do
            {
                code = $"SV{nextNum:D3}";
                nextNum++;
            } while (allStudents.Any(s => s.StudentCode.Equals(code, StringComparison.OrdinalIgnoreCase)));

            var newStudent = new Student
            {
                StudentCode = code,
                FullName = input.FullName.Trim(),
                Email = normalizedEmail,
                PhoneNumber = string.IsNullOrWhiteSpace(input.PhoneNumber) ? null : input.PhoneNumber.Trim(),
                DateOfBirth = input.DateOfBirth,
                Major = input.Major.Trim()
            };

            var (created, createError) = await _studentService.CreateStudentAsync(newStudent);
            if (!created)
            {
                ModelState.AddModelError(string.Empty, createError ?? "Không thể tạo hồ sơ sinh viên mới.");
                var errVm = await BuildViewModelAsync(input);
                return View(nameof(Index), errVm);
            }

            studentId = newStudent.Id;
            studentCodeLabel = newStudent.StudentCode;
        }
        else
        {
            studentId = existingStudent.Id;
            studentCodeLabel = existingStudent.StudentCode;
        }

        var (enrolled, enrollError, _) = await _enrollmentService.EnrollStudentAsync(
            studentId,
            input.CourseId,
            isStudentRequest: !isAdmin);

        if (!enrolled)
        {
            TempData["ErrorMessage"] = enrollError;
        }
        else
        {
            var enrolledStudent = await _studentService.GetStudentByIdAsync(studentId);
            var enrolledCourse = await _courseService.GetCourseByIdAsync(input.CourseId);
            if (enrolledStudent != null && enrolledCourse != null)
            {
                await _studentMail.QueueEnrollmentApprovedLetterAsync(enrolledStudent, enrolledCourse);
            }
            TempData["SuccessMessage"] = $"Đã đăng ký thành công khóa học cho {input.FullName} (Mã SV: {studentCodeLabel})!";
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Ghi danh nhanh 1 chạm từ danh sách khóa học đang mở.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> QuickEnroll(int courseId, int? studentId)
    {
        bool isAdmin = User.IsInRole(UserRoles.Admin);
        int targetStudentId;

        if (studentId.HasValue && isAdmin)
        {
            targetStudentId = studentId.Value;
        }
        else
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            var allStudents = (await _studentService.GetAllStudentsAsync()).ToList();
            var currentStudent = allStudents.FirstOrDefault(s =>
                s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

            if (currentStudent == null)
            {
                if (string.IsNullOrWhiteSpace(email))
                {
                    TempData["ErrorMessage"] = "Vui lòng điền thông tin người học vào form đăng ký bên trái.";
                    return RedirectToAction(nameof(Index));
                }

                int nextNum = allStudents.Count + 1;
                string code;
                do
                {
                    code = $"SV{nextNum:D3}";
                    nextNum++;
                } while (allStudents.Any(s => s.StudentCode.Equals(code, StringComparison.OrdinalIgnoreCase)));

                currentStudent = new Student
                {
                    StudentCode = code,
                    FullName = User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Học viên mới",
                    Email = email,
                    DateOfBirth = new DateTime(2005, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    Major = "Công nghệ Thông tin"
                };

                var (created, createErr) = await _studentService.CreateStudentAsync(currentStudent);
                if (!created)
                {
                    TempData["ErrorMessage"] = createErr;
                    return RedirectToAction(nameof(Index));
                }
            }

            targetStudentId = currentStudent.Id;
        }

        var (success, errorMessage, _) = await _enrollmentService.EnrollStudentAsync(
            targetStudentId,
            courseId,
            isStudentRequest: !isAdmin);

        if (!success)
        {
            TempData["ErrorMessage"] = errorMessage;
        }
        else
        {
            var enrolledStudent = await _studentService.GetStudentByIdAsync(targetStudentId);
            var enrolledCourse = await _courseService.GetCourseByIdAsync(courseId);
            if (enrolledStudent != null && enrolledCourse != null)
            {
                await _studentMail.QueueEnrollmentApprovedLetterAsync(enrolledStudent, enrolledCourse);
            }
            TempData["SuccessMessage"] = "Đã đăng ký khóa học thành công (Đã xác nhận & gửi thông báo tới Hộp thư Sinh viên)!";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> CancelEnrollment(int enrollmentId)
    {
        if (!User.IsInRole(UserRoles.Admin))
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            var allEnrollments = await _enrollmentService.GetAllEnrollmentsAsync();
            var target = allEnrollments.FirstOrDefault(e => e.Id == enrollmentId);
            if (target == null || target.Student == null ||
                !target.Student.Email.Equals(email, StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "Hạn chế tài khoản Student: Bạn chỉ được phép hủy đăng ký của chính mình.";
                return RedirectToAction(nameof(Index));
            }
            if (target.Status == EnrollmentStatus.Approved)
            {
                TempData["ErrorMessage"] = "Khóa học đã được Admin xác nhận. Vui lòng liên hệ Admin nếu muốn hủy.";
                return RedirectToAction(nameof(Index));
            }
        }

        await _enrollmentService.RemoveEnrollmentAsync(enrollmentId);
        TempData["SuccessMessage"] = "Đã hủy yêu cầu đăng ký khóa học.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<NewCourseEnrollmentViewModel> BuildViewModelAsync(NewStudentEnrollmentInput? formOverride = null)
    {
        var courses = (await _courseService.GetAllCoursesAsync()).ToList();
        var allStudents = (await _studentService.GetAllStudentsAsync()).ToList();
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var fullName = User.FindFirstValue("FullName") ?? User.Identity?.Name ?? string.Empty;

        var matchedStudent = allStudents.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(email) &&
            s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        Student? currentStudentDetails = null;
        if (matchedStudent != null)
        {
            currentStudentDetails = await _studentService.GetStudentDetailsAsync(matchedStudent.Id);
        }

        var courseStatuses = currentStudentDetails?.Enrollments
            .GroupBy(e => e.CourseId)
            .ToDictionary(g => g.Key, g => g.First().Status) ?? new Dictionary<int, string>();

        var enrolledCourseIds = courseStatuses
            .Where(kv => kv.Value == EnrollmentStatus.Pending || kv.Value == EnrollmentStatus.Approved)
            .Select(kv => kv.Key)
            .ToHashSet();

        var form = formOverride ?? new NewStudentEnrollmentInput
        {
            FullName = matchedStudent?.FullName ?? (User.IsInRole(UserRoles.Student) ? fullName : string.Empty),
            Email = matchedStudent?.Email ?? (User.IsInRole(UserRoles.Student) ? email : string.Empty),
            PhoneNumber = matchedStudent?.PhoneNumber,
            DateOfBirth = matchedStudent?.DateOfBirth ?? new DateTime(2005, 1, 1),
            Major = matchedStudent?.Major ?? "Công nghệ Thông tin"
        };

        return new NewCourseEnrollmentViewModel
        {
            Form = form,
            Courses = courses,
            CurrentStudent = currentStudentDetails,
            AllStudents = allStudents,
            EnrolledCourseIds = enrolledCourseIds,
            CourseStatuses = courseStatuses
        };
    }
}
