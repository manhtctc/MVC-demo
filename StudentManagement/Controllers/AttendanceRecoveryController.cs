using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP &amp; DIP] Quản lý Điểm danh &amp; Khôi phục điểm danh:
/// - Student: Xem báo cáo chuyên cần từng học phần, xem các buổi vắng và gửi/hủy Đơn xin khôi phục điểm danh.
/// - Admin / Instructor: Xét duyệt (Khôi phục / Từ chối) yêu cầu khôi phục điểm danh của sinh viên.
/// </summary>
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor},{UserRoles.Student}")]
public class AttendanceRecoveryController : Controller
{
    private readonly IStudentService _studentService;
    private readonly IInstructorService _instructorService;
    private readonly ICourseService _courseService;
    private readonly IStudentPortalService _portalService;

    public AttendanceRecoveryController(
        IStudentService studentService,
        IInstructorService instructorService,
        ICourseService courseService,
        IStudentPortalService portalService)
    {
        _studentService = studentService;
        _instructorService = instructorService;
        _courseService = courseService;
        _portalService = portalService;
    }

    public async Task<IActionResult> Index(int? courseId = null, DateTime? sessionDate = null, int? slot = null, string? room = null)
    {
        if (User.IsInRole(UserRoles.Admin) || User.IsInRole(UserRoles.Instructor))
        {
            var vm = await BuildManageViewModelAsync();
            return View("Manage", vm);
        }

        return RedirectToAction("AttendanceRecoveryForm", "OnlineServices", new
        {
            courseId,
            sessionDate = sessionDate?.ToString("yyyy-MM-dd"),
            slot,
            room
        });
    }

    /// <summary>
    /// [Giảng viên] Bước 2: Xác nhận sinh viên có mặt trong lớp phụ trách và chuyển lên Phòng Đào tạo (Admin) phê duyệt.
    /// Giảng viên chỉ được xác nhận các đơn thuộc học phần mình trực tiếp giảng dạy.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Instructor)]
    public async Task<IActionResult> InstructorConfirm(int requestId, bool confirm, string? note)
    {
        if (User.IsInRole(UserRoles.Admin))
        {
            TempData["ErrorMessage"] = "Tài khoản Admin sử dụng thao tác phê duyệt của Phòng Đào tạo.";
            return RedirectToAction(nameof(Index));
        }

        var instructor = await ResolveCurrentInstructorAsync();
        if (instructor == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ Giảng viên gắn với tài khoản hiện tại.";
            return RedirectToAction(nameof(Index));
        }

        var allServices = await _portalService.GetAllOnlineServicesAsync();
        var req = allServices.FirstOrDefault(r => r.Id == requestId);
        if (req == null || !req.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] = "Không tìm thấy đơn khôi phục điểm danh.";
            return RedirectToAction(nameof(Index));
        }

        var course = req.CourseId.HasValue ? await _courseService.GetCourseByIdAsync(req.CourseId.Value) : null;
        if (course == null || course.InstructorId != instructor.Id)
        {
            TempData["ErrorMessage"] = "Bạn chỉ có quyền xác nhận đơn khôi phục điểm danh thuộc các học phần mình phụ trách.";
            return RedirectToAction(nameof(Index));
        }

        var displayName = $"{instructor.AcademicTitle} {instructor.FullName}".Trim();
        var (success, message) = await _portalService.InstructorConfirmAttendanceRecoveryAsync(requestId, displayName, confirm, note);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// [Admin - Phòng Đào tạo] Bước 3: Phê duyệt cuối cùng và chính thức khôi phục điểm danh cho sinh viên (Close).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> AdminApprove(int requestId, bool approve, string? note)
    {
        var (success, message) = await _portalService.AdminReviewAttendanceRecoveryAsync(requestId, approve, note);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    private async Task<Instructor?> ResolveCurrentInstructorAsync()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var allInstructors = await _instructorService.GetAllInstructorsAsync();
        return allInstructors.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(email) &&
            i.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<AttendanceRecoveryManageViewModel> BuildManageViewModelAsync()
    {
        bool isAdmin = User.IsInRole(UserRoles.Admin);
        var currentInstructor = isAdmin ? null : await ResolveCurrentInstructorAsync();

        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var allStudents = (await _studentService.GetAllStudentsAsync()).ToDictionary(s => s.Id);
        var allServices = await _portalService.GetAllOnlineServicesAsync();

        var recoveryOnly = allServices
            .Where(r => r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Với Giảng viên: chỉ hiển thị đơn thuộc các học phần mình trực tiếp phụ trách
        if (!isAdmin)
        {
            var myCourseIds = currentInstructor != null
                ? allCourses.Values.Where(c => c.InstructorId == currentInstructor.Id).Select(c => c.Id).ToHashSet()
                : new HashSet<int>();

            recoveryOnly = recoveryOnly
                .Where(r => r.CourseId.HasValue && myCourseIds.Contains(r.CourseId.Value))
                .ToList();
        }

        var rows = recoveryOnly.Select(r =>
        {
            allStudents.TryGetValue(r.StudentId, out var st);
            Course? cr = r.CourseId.HasValue && allCourses.TryGetValue(r.CourseId.Value, out var foundCourse) ? foundCourse : null;
            string instName = cr?.Instructor != null
                ? $"{cr.Instructor.AcademicTitle} {cr.Instructor.FullName}".Trim()
                : "Chưa phân công";

            return new AttendanceRecoveryManageRow
            {
                Request = r,
                StudentCode = st?.StudentCode ?? $"SV#{r.StudentId}",
                StudentName = st?.FullName ?? "Sinh viên",
                StudentEmail = st?.Email ?? string.Empty,
                CourseCode = cr?.CourseCode ?? (r.CourseId.HasValue ? $"HP#{r.CourseId}" : "—"),
                CourseTitle = cr?.Title ?? "Học phần",
                InstructorName = instName,
                CourseInstructorId = cr?.InstructorId
            };
        }).ToList();

        return new AttendanceRecoveryManageViewModel
        {
            IsAdmin = isAdmin,
            CurrentActorName = isAdmin
                ? "Phòng Đào tạo (Admin)"
                : (currentInstructor != null ? $"{currentInstructor.AcademicTitle} {currentInstructor.FullName}".Trim() : (User.Identity?.Name ?? "Giảng viên")),
            WaitingInstructorRows = rows.Where(x => x.Request.Status == OnlineServiceStatus.Processing).ToList(),
            WaitingAdminRows = rows.Where(x => x.Request.Status == OnlineServiceStatus.InstructorConfirmed).ToList(),
            ProcessedRows = rows.Where(x =>
                x.Request.Status == OnlineServiceStatus.Closed ||
                x.Request.Status == OnlineServiceStatus.Rejected ||
                x.Request.Status == OnlineServiceStatus.Cancelled).ToList()
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> Submit([Bind(Prefix = "Form")] AttendanceRecoveryInput input)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            var invalidVm = await BuildStudentRecoveryViewModelAsync(input);
            return View(nameof(Index), invalidVm);
        }

        bool isEnrolled = student.Enrollments.Any(e =>
            e.CourseId == input.CourseId &&
            (e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending));

        if (!isEnrolled)
        {
            TempData["ErrorMessage"] = "Bạn chỉ có thể gửi đơn khôi phục điểm danh cho học phần mà mình đang theo học.";
            return RedirectToAction(nameof(Index));
        }

        var course = await _courseService.GetCourseByIdAsync(input.CourseId);
        var defaultRoom = string.IsNullOrWhiteSpace(input.Room) && course != null
            ? (_portalService.GetCourseWeeklyBlueprint(course).FirstOrDefault(s => s.Slot == input.SlotIndex).Room ?? "Phòng học theo TKB")
            : input.Room.Trim();

        var request = new AttendanceRecoveryRequest
        {
            StudentId = student.Id,
            CourseId = input.CourseId,
            SessionDate = input.SessionDate.Date,
            SlotIndex = input.SlotIndex,
            Room = defaultRoom,
            ReasonCategory = input.ReasonCategory.Trim(),
            ReasonDetail = input.ReasonDetail.Trim(),
            EvidenceNote = string.IsNullOrWhiteSpace(input.EvidenceNote) ? null : input.EvidenceNote.Trim()
        };

        var (success, message) = await _portalService.CreateRecoveryRequestAsync(request);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> Cancel(int requestId)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên.";
            return RedirectToAction(nameof(Index));
        }

        var (success, message) = await _portalService.CancelRecoveryRequestAsync(requestId, student.Id);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor}")]
    public async Task<IActionResult> Review(int requestId, bool approve, string? reviewerNote)
    {
        var (success, message) = await _portalService.ReviewRecoveryRequestAsync(requestId, approve, reviewerNote);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    private async Task<Student?> ResolveCurrentStudentAsync()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var allStudents = await _studentService.GetAllStudentsAsync();
        var matched = allStudents.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(email) &&
            s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        return matched == null ? null : await _studentService.GetStudentDetailsAsync(matched.Id);
    }

    private async Task<StudentAttendanceRecoveryViewModel> BuildStudentRecoveryViewModelAsync(AttendanceRecoveryInput form)
    {
        var student = await ResolveCurrentStudentAsync();
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var requests = student != null
            ? await _portalService.GetRecoveryRequestsByStudentAsync(student.Id)
            : Array.Empty<AttendanceRecoveryRequest>();

        var summaries = new List<AttendanceCourseSummary>();
        var absentSessions = new List<RecoverableSessionItem>();
        var enrolledCourses = new List<Course>();

        var activeEnrollments = (student?.Enrollments ?? new List<Enrollment>())
            .Where(e => e.Status == EnrollmentStatus.Approved)
            .OrderBy(e => e.Course?.CourseCode)
            .ToList();

        var today = DateTime.Today;
        var scanStart = today.AddDays(-27); // 4 tuần gần nhất (chu kỳ điểm danh học kỳ)

        foreach (var enrollment in activeEnrollments)
        {
            if (!allCourses.TryGetValue(enrollment.CourseId, out var course)) continue;
            enrolledCourses.Add(course);

            var blueprint = _portalService.GetCourseWeeklyBlueprint(course);
            var instructorName = course.Instructor != null
                ? $"{course.Instructor.AcademicTitle} {course.Instructor.FullName}"
                : "Đang phân công";

            int attended = 0, restored = 0, absent = 0, pendingRec = 0;

            for (var date = scanStart; date <= today; date = date.AddDays(1))
            {
                foreach (var bp in blueprint.Where(b => b.Day == date.DayOfWeek))
                {
                    var state = _portalService.ResolveSessionAttendanceState(
                        student!.Id, course, enrollment.Status, date, bp.Slot, requests);

                    if (state == "NotYet" || state == "Pending") continue;

                    switch (state)
                    {
                        case "Attended":
                            attended++;
                            break;
                        case "Restored":
                            restored++;
                            break;
                        case "PendingRecovery":
                            pendingRec++;
                            absent++;
                            break;
                        case "Absent":
                            absent++;
                            break;
                    }

                    // Liệt kê tất cả buổi mặc định Vắng (hoặc đã có đơn khôi phục cho buổi đó)
                    if (_portalService.IsDefaultAbsentSession(student.Id, course, date, bp.Slot)
                        || state == "PendingRecovery"
                        || state == "Restored")
                    {
                        var req = requests.FirstOrDefault(r =>
                            r.CourseId == course.Id &&
                            r.SessionDate.Date == date.Date &&
                            r.SlotIndex == bp.Slot);

                        absentSessions.Add(new RecoverableSessionItem
                        {
                            CourseId = course.Id,
                            CourseCode = course.CourseCode,
                            CourseTitle = course.Title,
                            ClassCode = bp.ClassCode,
                            InstructorName = instructorName,
                            SessionDate = date,
                            SlotIndex = bp.Slot,
                            SlotTimeLabel = _portalService.GetSlotTimeLabel(bp.Slot),
                            Room = bp.Room,
                            State = state,
                            RequestId = req?.Id
                        });
                    }
                }
            }

            summaries.Add(new AttendanceCourseSummary
            {
                CourseId = course.Id,
                CourseCode = course.CourseCode,
                CourseTitle = course.Title,
                InstructorName = instructorName,
                TotalPlannedSessions = Math.Max(blueprint.Count * 10, attended + restored + absent),
                AttendedCount = attended,
                RestoredCount = restored,
                AbsentCount = absent,
                PendingRecoveryCount = pendingRec
            });
        }

        // Nếu Form chưa chọn CourseId cụ thể -> tự động điền theo buổi Vắng gần nhất chưa gửi đơn
        if (form.CourseId == 0)
        {
            var firstAbsent = absentSessions
                .Where(s => s.State == "Absent")
                .OrderByDescending(s => s.SessionDate)
                .FirstOrDefault();

            if (firstAbsent != null)
            {
                form.CourseId = firstAbsent.CourseId;
                form.SessionDate = firstAbsent.SessionDate;
                form.SlotIndex = firstAbsent.SlotIndex;
                form.Room = firstAbsent.Room;
            }
            else if (enrolledCourses.Count > 0)
            {
                form.CourseId = enrolledCourses[0].Id;
            }
        }

        return new StudentAttendanceRecoveryViewModel
        {
            CurrentStudent = student,
            CourseSummaries = summaries,
            AbsentSessions = absentSessions.OrderByDescending(s => s.SessionDate).ToList(),
            Requests = requests,
            EnrolledCourses = enrolledCourses,
            CourseLookup = allCourses,
            Form = form
        };
    }

    private async Task<AdminAttendanceRecoveryViewModel> BuildAdminManageViewModelAsync()
    {
        var allRequests = await _portalService.GetAllRecoveryRequestsAsync();
        var students = (await _studentService.GetAllStudentsAsync()).ToDictionary(s => s.Id);
        var courses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);

        var items = allRequests.Select(r =>
        {
            students.TryGetValue(r.StudentId, out var st);
            courses.TryGetValue(r.CourseId, out var cr);
            return new AdminAttendanceRecoveryItem
            {
                Request = r,
                StudentCode = st?.StudentCode ?? $"SV#{r.StudentId}",
                StudentName = st?.FullName ?? "Sinh viên",
                StudentEmail = st?.Email ?? string.Empty,
                CourseCode = cr?.CourseCode ?? $"MH#{r.CourseId}",
                CourseTitle = cr?.Title ?? "Học phần",
                SlotTimeLabel = _portalService.GetSlotTimeLabel(r.SlotIndex)
            };
        }).ToList();

        return new AdminAttendanceRecoveryViewModel
        {
            PendingRequests = items.Where(i => i.Request.Status == AttendanceRecoveryStatus.Pending).ToList(),
            ProcessedRequests = items.Where(i => i.Request.Status != AttendanceRecoveryStatus.Pending).ToList()
        };
    }
}
