using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [Admin Only] Trung tâm Gửi Thông báo tới Sinh viên đã đăng ký học (Cổng Sinh viên + Gmail SMTP tùy chọn).
/// </summary>
[Authorize(Roles = UserRoles.Admin)]
public class AdminMailController : Controller
{
    private readonly StudentAccountMail _mail;
    private readonly IStudentService _studentService;
    private readonly IEnrollmentService _enrollmentService;
    private readonly ICourseService _courseService;

    public AdminMailController(
        StudentAccountMail mail,
        IStudentService studentService,
        IEnrollmentService enrollmentService,
        ICourseService courseService)
    {
        _mail = mail;
        _studentService = studentService;
        _enrollmentService = enrollmentService;
        _courseService = courseService;
    }

    public async Task<IActionResult> Index()
    {
        var (settings, isConfigured, hasPassword, source) = _mail.GetEffectiveSettings();
        var records = _mail.GetAllRecords();
        var allStudents = (await _studentService.GetAllStudentsAsync()).ToList();
        var allCourses = (await _courseService.GetAllCoursesAsync()).OrderBy(c => c.CourseCode).ToList();
        var allEnrollments = (await _enrollmentService.GetAllEnrollmentsAsync()).ToList();

        var courseMap = allCourses.ToDictionary(c => c.Id);
        var activeEnrollments = allEnrollments
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .ToList();

        var studentRecipients = allStudents
            .Select(s =>
            {
                var studentEnrolls = activeEnrollments.Where(e => e.StudentId == s.Id).ToList();
                var courseCodes = studentEnrolls
                    .Select(e => courseMap.TryGetValue(e.CourseId, out var c) ? c.CourseCode : e.Course?.CourseCode)
                    .Where(code => !string.IsNullOrWhiteSpace(code))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(code => code)
                    .ToList();

                return new EnrolledStudentOption
                {
                    StudentId = s.Id,
                    StudentCode = s.StudentCode,
                    FullName = s.FullName,
                    Email = s.Email,
                    IsGmail = StudentAccountMail.IsGmailAddress(s.Email, out _),
                    HasEnrollment = studentEnrolls.Count > 0,
                    ApprovedCount = studentEnrolls.Count(e => e.Status == EnrollmentStatus.Approved),
                    PendingCount = studentEnrolls.Count(e => e.Status == EnrollmentStatus.Pending),
                    CourseSummary = string.Join(", ", courseCodes)
                };
            })
            .OrderByDescending(s => s.HasEnrollment)
            .ThenBy(s => s.StudentCode)
            .ToList();

        var courseRecipients = allCourses
            .Select(c =>
            {
                var cEnrolls = activeEnrollments.Where(e => e.CourseId == c.Id).ToList();
                return new CourseRecipientOption
                {
                    CourseId = c.Id,
                    CourseCode = c.CourseCode,
                    Title = c.Title,
                    EnrolledStudentCount = cEnrolls.Select(e => e.StudentId).Distinct().Count(),
                    ApprovedStudentCount = cEnrolls.Where(e => e.Status == EnrollmentStatus.Approved).Select(e => e.StudentId).Distinct().Count(),
                    PendingStudentCount = cEnrolls.Where(e => e.Status == EnrollmentStatus.Pending).Select(e => e.StudentId).Distinct().Count()
                };
            })
            .ToList();

        var gmailStudents = allStudents
            .Where(s => StudentAccountMail.IsGmailAddress(s.Email, out _))
            .OrderBy(s => s.StudentCode)
            .ToList();

        var vm = new AdminMailCenterViewModel
        {
            Settings = new StudentMailSettings
            {
                SenderEmail = settings.SenderEmail,
                AppPassword = string.Empty, // Không xuất ngược mật khẩu ứng dụng ra HTML
                SenderDisplayName = settings.SenderDisplayName,
                PortalBaseUrl = settings.PortalBaseUrl,
                SmtpHost = settings.SmtpHost,
                SmtpPort = settings.SmtpPort,
                AutoSendOnRegister = settings.AutoSendOnRegister,
                AutoSendOnLogin = settings.AutoSendOnLogin,
                AutoSendOnEnrollmentApproved = settings.AutoSendOnEnrollmentApproved
            },
            HasAppPassword = hasPassword,
            IsConfigured = isConfigured,
            ConfigSource = source,
            Records = records,
            GmailStudents = gmailStudents,
            StudentRecipients = studentRecipients,
            CourseRecipients = courseRecipients
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SaveSettings(
        string senderEmail,
        string? appPassword,
        string senderDisplayName,
        string portalBaseUrl,
        bool autoSendOnRegister,
        bool autoSendOnLogin,
        bool autoSendOnEnrollmentApproved,
        string? smtpHost,
        int? smtpPort)
    {
        var (success, message) = _mail.SaveSettings(
            senderEmail,
            appPassword,
            senderDisplayName,
            portalBaseUrl,
            autoSendOnRegister,
            autoSendOnLogin,
            autoSendOnEnrollmentApproved,
            smtpHost,
            smtpPort);

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SyncGmailAll()
    {
        var (success, message) = _mail.QueueUnsentRecordsForGmailSync();
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTest(string testEmail, CancellationToken ct)
    {
        var (success, message) = await _mail.SendTestLetterAsync(testEmail, ct);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(int id, CancellationToken ct)
    {
        var (success, message) = await _mail.TryDeliverRecordNowAsync(id, ct);
        TempData[success ? "SuccessMessage" : "WarningMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendCustomLetter(
        string? targetMode,
        int? studentId,
        int? courseId,
        string subject,
        string content,
        CancellationToken ct)
    {
        var mode = string.IsNullOrWhiteSpace(targetMode)
            ? (studentId.HasValue ? "single" : "all_enrolled")
            : targetMode.Trim().ToLowerInvariant();

        var allStudents = (await _studentService.GetAllStudentsAsync()).ToList();
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToList();
        var allEnrollments = (await _enrollmentService.GetAllEnrollmentsAsync()).ToList();

        var studentMap = allStudents.ToDictionary(s => s.Id);
        var courseMap = allCourses.ToDictionary(c => c.Id);
        var activeEnrollments = allEnrollments
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .ToList();

        if (mode == "all_enrolled")
        {
            var recipients = activeEnrollments
                .GroupBy(e => e.StudentId)
                .Where(g => studentMap.ContainsKey(g.Key))
                .Select(g =>
                {
                    var st = studentMap[g.Key];
                    var summary = string.Join(", ", g
                        .Select(e => courseMap.TryGetValue(e.CourseId, out var c) ? $"{c.CourseCode} ({c.Title})" : null)
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Distinct());
                    return (st, (string?)summary);
                })
                .OrderBy(x => x.st.StudentCode)
                .ToList();

            var (ok, msg, _, _) = await _mail.SendBulkAdminLettersAsync(
                recipients,
                subject,
                content,
                "Thông báo từ Admin tới toàn bộ SV đã đăng ký học",
                ct);

            TempData[ok ? "SuccessMessage" : "ErrorMessage"] = msg;
            return RedirectToAction(nameof(Index));
        }

        if (mode == "by_course")
        {
            if (!courseId.HasValue || !courseMap.TryGetValue(courseId.Value, out var course))
            {
                TempData["ErrorMessage"] = "Vui lòng chọn học phần cần gửi thông báo.";
                return RedirectToAction(nameof(Index));
            }

            var recipients = activeEnrollments
                .Where(e => e.CourseId == course.Id && studentMap.ContainsKey(e.StudentId))
                .Select(e => studentMap[e.StudentId])
                .DistinctBy(s => s.Id)
                .OrderBy(s => s.StudentCode)
                .Select(st => (st, (string?)$"{course.CourseCode} - {course.Title} ({course.Credits} tín chỉ)"))
                .ToList();

            if (recipients.Count == 0)
            {
                TempData["ErrorMessage"] = $"Học phần {course.CourseCode} hiện chưa có sinh viên nào đăng ký.";
                return RedirectToAction(nameof(Index));
            }

            var (ok, msg, _, _) = await _mail.SendBulkAdminLettersAsync(
                recipients,
                subject,
                content,
                $"Thông báo lớp học phần {course.CourseCode}",
                ct);

            TempData[ok ? "SuccessMessage" : "ErrorMessage"] = msg;
            return RedirectToAction(nameof(Index));
        }

        // Chế độ gửi tới 1 sinh viên cụ thể
        if (!studentId.HasValue)
        {
            TempData["ErrorMessage"] = "Vui lòng chọn sinh viên cần gửi thông báo.";
            return RedirectToAction(nameof(Index));
        }

        var student = await _studentService.GetStudentByIdAsync(studentId.Value);
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy sinh viên được chọn.";
            return RedirectToAction(nameof(Index));
        }

        var enrolledCourses = activeEnrollments
            .Where(e => e.StudentId == student.Id && courseMap.ContainsKey(e.CourseId))
            .Select(e => $"{courseMap[e.CourseId].CourseCode} - {courseMap[e.CourseId].Title}")
            .Distinct()
            .ToList();

        var finalBody = string.IsNullOrWhiteSpace(content) ? string.Empty : content.Trim();
        if (enrolledCourses.Count > 0 && !finalBody.Contains("Học phần đã đăng ký", StringComparison.OrdinalIgnoreCase))
        {
            finalBody = $"{finalBody}\n\nHọc phần đã đăng ký của bạn: {string.Join("; ", enrolledCourses)}";
        }

        var (success, message, _) = await _mail.SendCustomAdminLetterAsync(
            student,
            subject,
            finalBody,
            enrolledCourses.Count > 0
                ? "Thông báo từ Admin tới Sinh viên đã đăng ký học"
                : "Thông báo trực tiếp từ Ban Quản trị Admin",
            ct);

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Preview(int id)
    {
        var record = _mail.GetRecordById(id);
        if (record == null) return NotFound("Không tìm thấy bức thư này.");

        var html = _mail.RenderLetterHtml(record);
        return Content(html, "text/html; charset=utf-8");
    }
}
