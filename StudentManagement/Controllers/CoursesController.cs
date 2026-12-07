using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using StudentManagement.Models;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Grading;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// Controller quản lý Khóa học, Phân công Giảng viên và Đăng ký học phần.
/// Áp dụng SRP &amp; DIP.
/// Phân quyền:
/// - Xem danh sách/chi tiết: Admin, Instructor, Student
/// - Tạo/Sửa/Xóa khóa học &amp; Phân công giảng viên: Admin
/// - Cập nhật điểm &amp; Điểm danh sinh viên: Admin, Instructor
/// - Ghi danh / Hủy đăng ký học phần: Admin, Student
/// </summary>
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor},{UserRoles.Student}")]
public class CoursesController : Controller
{
    private readonly ICourseService _courseService;
    private readonly IInstructorService _instructorService;
    private readonly IStudentService _studentService;
    private readonly IEnrollmentService _enrollmentService;
    private readonly IGradeClassifier _gradeClassifier;
    private readonly IStudentPortalService _portalService;
    private readonly StudentAccountMail _studentMail;

    public CoursesController(
        ICourseService courseService,
        IInstructorService instructorService,
        IStudentService studentService,
        IEnrollmentService enrollmentService,
        IGradeClassifier gradeClassifier,
        IStudentPortalService portalService,
        StudentAccountMail studentMail)
    {
        _courseService = courseService;
        _instructorService = instructorService;
        _studentService = studentService;
        _enrollmentService = enrollmentService;
        _gradeClassifier = gradeClassifier;
        _portalService = portalService;
        _studentMail = studentMail;
    }

    public async Task<IActionResult> Index(int? year = null, int? week = null)
    {
        if (User.IsInRole(UserRoles.Student) && !User.IsInRole(UserRoles.Admin) && !User.IsInRole(UserRoles.Instructor))
        {
            var scheduleVm = await BuildStudentScheduleViewModelAsync(year, week);
            return View("StudentSchedule", scheduleVm);
        }

        var courses = await _courseService.GetAllCoursesAsync();
        return View(courses);
    }

    [Authorize(Roles = $"{UserRoles.Instructor},{UserRoles.Admin}")]
    public async Task<IActionResult> TeachingSchedule(int? year = null, int? week = null, int? instructorId = null)
    {
        var allInstructors = await _instructorService.GetAllInstructorsAsync();
        var allCourses = await _courseService.GetAllCoursesAsync();
        var allEnrollments = await _enrollmentService.GetAllEnrollmentsAsync();
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;

        Instructor? currentInstructor = null;
        if (instructorId.HasValue && User.IsInRole(UserRoles.Admin))
        {
            currentInstructor = allInstructors.FirstOrDefault(i => i.Id == instructorId.Value);
        }

        currentInstructor ??= allInstructors.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(email) &&
            i.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        currentInstructor ??= allInstructors.FirstOrDefault();

        var today = DateTime.Today;
        int selectedYear = year ?? today.Year;
        var availableYears = new[] { today.Year - 1, today.Year, today.Year + 1 };
        if (!availableYears.Contains(selectedYear))
        {
            selectedYear = today.Year;
        }

        var weeks = BuildWeeksOfYear(selectedYear);
        var todayWeeks = BuildWeeksOfYear(today.Year);
        int todayWeekNum = todayWeeks.FirstOrDefault(w => today >= w.StartDate && today <= w.EndDate)?.WeekNumber ?? 1;
        int defaultWeek = selectedYear == today.Year ? todayWeekNum : 1;
        int selectedWeek = (week.HasValue && weeks.Any(w => w.WeekNumber == week.Value)) ? week.Value : defaultWeek;
        var currentWeekOption = weeks.First(w => w.WeekNumber == selectedWeek);
        var weekStart = currentWeekOption.StartDate;

        // Tính tuần trước / tuần sau
        int prevWeek = selectedWeek - 1;
        int prevWeekYear = selectedYear;
        if (prevWeek < 1)
        {
            prevWeekYear = Math.Max(availableYears.First(), selectedYear - 1);
            prevWeek = prevWeekYear == selectedYear ? 1 : BuildWeeksOfYear(prevWeekYear).Count;
        }

        int nextWeek = selectedWeek + 1;
        int nextWeekYear = selectedYear;
        if (nextWeek > weeks.Count)
        {
            nextWeekYear = Math.Min(availableYears.Last(), selectedYear + 1);
            nextWeek = nextWeekYear == selectedYear ? weeks.Count : 1;
        }

        var myCourses = currentInstructor != null
            ? allCourses.Where(c => c.InstructorId == currentInstructor.Id).OrderBy(c => c.CourseCode).ToList()
            : new List<Course>();

        var myCourseIds = myCourses.Select(c => c.Id).ToHashSet();
        var myApprovedEnrollments = allEnrollments
            .Where(e => myCourseIds.Contains(e.CourseId) && e.Status == EnrollmentStatus.Approved)
            .ToList();

        var sessions = new List<TeachingSessionItem>();
        var courseSummaries = new List<TeachingCourseSummary>();

        foreach (var course in myCourses)
        {
            var courseEnrolls = myApprovedEnrollments.Where(e => e.CourseId == course.Id).ToList();
            int studentCount = courseEnrolls.Count;
            int gradedCount = courseEnrolls.Count(e => e.Grade.HasValue);
            var courseSlots = _portalService.GetCourseWeeklyBlueprint(course);
            var courseAttendance = await _portalService.GetAttendanceByCourseAsync(course.Id);

            foreach (var bp in courseSlots)
            {
                int dayOffset = bp.Day == DayOfWeek.Sunday ? 6 : ((int)bp.Day - 1);
                var sessionDate = weekStart.AddDays(dayOffset);
                string status = sessionDate.Date < today
                    ? "Completed"
                    : (sessionDate.Date == today ? "Today" : "Upcoming");

                var slotRecords = courseAttendance
                    .Where(a => a.SessionDate.Date == sessionDate.Date && a.SlotIndex == bp.Slot)
                    .ToList();

                sessions.Add(new TeachingSessionItem
                {
                    CourseId = course.Id,
                    CourseCode = course.CourseCode,
                    ClassCode = bp.ClassCode,
                    CourseTitle = course.Title,
                    Credits = course.Credits,
                    DayOfWeek = bp.Day,
                    SessionDate = sessionDate,
                    SlotIndex = bp.Slot,
                    Room = bp.Room,
                    SessionType = bp.Mode,
                    StudentCount = studentCount,
                    GradedCount = gradedCount,
                    SessionStatus = status,
                    IsAttendanceTaken = slotRecords.Count > 0,
                    AttendancePresentCount = slotRecords.Count(r =>
                        r.Status == AttendanceRecordStatus.Present ||
                        r.Status == AttendanceRecordStatus.Late)
                });
            }

            courseSummaries.Add(new TeachingCourseSummary
            {
                CourseId = course.Id,
                CourseCode = course.CourseCode,
                ClassCode = courseSlots.Count > 0 ? courseSlots[0].ClassCode : $"{course.CourseCode}-K21",
                CourseTitle = course.Title,
                Credits = course.Credits,
                StudentCount = studentCount,
                GradedCount = gradedCount,
                ScheduleText = string.Join(" · ", courseSlots.Select(s => $"{FormatDayShort(s.Day)} (Slot {s.Slot})")),
                RoomsText = string.Join(", ", courseSlots.Select(s => s.Room).Distinct())
            });
        }

        int pendingOnlineServices = await _portalService.GetPendingAttendanceRecoveryCountForCoursesAsync(myCourseIds);

        var vm = new InstructorTeachingScheduleViewModel
        {
            CurrentInstructor = currentInstructor,
            InstructorCode = currentInstructor?.InstructorCode ?? "GV",
            InstructorDisplayName = currentInstructor != null
                ? $"{currentInstructor.AcademicTitle} {currentInstructor.FullName}".Trim()
                : (User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Giảng viên"),
            Department = currentInstructor?.Department ?? string.Empty,
            CurrentSemester = _portalService.CurrentSemester,
            SelectedYear = selectedYear,
            SelectedWeek = selectedWeek,
            WeekStart = weekStart,
            AvailableYears = availableYears,
            AvailableWeeks = weeks,
            PrevWeek = prevWeek,
            PrevWeekYear = prevWeekYear,
            NextWeek = nextWeek,
            NextWeekYear = nextWeekYear,
            CurrentWeekNumber = todayWeekNum,
            CurrentWeekYear = today.Year,
            TotalAssignedCourses = myCourses.Count,
            TotalWeeklySlots = sessions.Count,
            TotalApprovedStudents = myApprovedEnrollments.Select(e => e.StudentId).Distinct().Count(),
            UngradedCount = myApprovedEnrollments.Count(e => !e.Grade.HasValue),
            PendingRecoveryCount = pendingOnlineServices,
            Sessions = sessions,
            AssignedCourses = courseSummaries
        };

        return View("TeachingSchedule", vm);
    }

    /// <summary>
    /// [Giảng viên / Admin] Trang Điểm danh sinh viên theo từng lớp học phần, ngày học &amp; ca học (Slot).
    /// Lưu xuống App_Data/csv/attendance_records.csv và đồng bộ trực tiếp lên Thời khóa biểu sinh viên.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = $"{UserRoles.Instructor},{UserRoles.Admin}")]
    public async Task<IActionResult> Attendance(int? courseId = null, DateTime? sessionDate = null, int? slot = null)
    {
        bool isAdmin = User.IsInRole(UserRoles.Admin);
        var allInstructors = (await _instructorService.GetAllInstructorsAsync()).ToList();
        var allCourses = (await _courseService.GetAllCoursesAsync()).OrderBy(c => c.CourseCode).ToList();
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;

        var currentInstructor = allInstructors.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(email) &&
            i.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        var myCourses = isAdmin
            ? allCourses
            : (currentInstructor != null
                ? allCourses.Where(c => c.InstructorId == currentInstructor.Id).ToList()
                : allCourses);

        if (myCourses.Count == 0)
        {
            myCourses = allCourses;
        }

        Course? selectedCourse = courseId.HasValue
            ? allCourses.FirstOrDefault(c => c.Id == courseId.Value)
            : myCourses.FirstOrDefault();

        selectedCourse ??= myCourses.FirstOrDefault();

        string instructorDisplayName = isAdmin
            ? "Phòng Đào tạo (Admin)"
            : (currentInstructor != null
                ? $"{currentInstructor.AcademicTitle} {currentInstructor.FullName}".Trim()
                : (User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Giảng viên"));

        bool canEdit = isAdmin || (selectedCourse != null && (currentInstructor == null || selectedCourse.InstructorId == currentInstructor.Id));
        var targetDate = (sessionDate ?? DateTime.Today).Date;

        var vm = new CourseAttendanceViewModel
        {
            SelectedCourse = selectedCourse,
            AvailableCourses = isAdmin ? allCourses : myCourses,
            InstructorDisplayName = instructorDisplayName,
            IsAdmin = isAdmin,
            CanEditSelectedCourse = canEdit,
            SessionDate = targetDate
        };

        if (selectedCourse != null)
        {
            var courseDetails = await _courseService.GetCourseDetailsAsync(selectedCourse.Id) ?? selectedCourse;
            var blueprint = _portalService.GetCourseWeeklyBlueprint(courseDetails);
            var matchedBp = slot.HasValue
                ? blueprint.FirstOrDefault(b => b.Slot == slot.Value)
                : blueprint.FirstOrDefault(b => b.Day == targetDate.DayOfWeek);

            int targetSlot = slot is >= 1 and <= 6
                ? slot.Value
                : (matchedBp.Slot > 0 ? matchedBp.Slot : (blueprint.Count > 0 ? blueprint[0].Slot : 1));

            var roomBp = blueprint.FirstOrDefault(b => b.Slot == targetSlot);
            vm.SlotIndex = targetSlot;
            vm.SlotTimeLabel = _portalService.GetSlotTimeLabel(targetSlot);
            vm.Room = !string.IsNullOrWhiteSpace(roomBp.Room) ? roomBp.Room : (blueprint.Count > 0 ? blueprint[0].Room : "Phòng theo TKB");
            vm.ClassCode = !string.IsNullOrWhiteSpace(roomBp.ClassCode) ? roomBp.ClassCode : (blueprint.Count > 0 ? blueprint[0].ClassCode : $"{courseDetails.CourseCode}-K21");

            var allCourseAttendance = await _portalService.GetAttendanceByCourseAsync(courseDetails.Id);
            var sessionRecords = allCourseAttendance
                .Where(a => a.SessionDate.Date == targetDate && a.SlotIndex == targetSlot)
                .ToDictionary(a => a.StudentId);

            vm.IsAlreadyTaken = sessionRecords.Count > 0;
            if (sessionRecords.Count > 0)
            {
                var latest = sessionRecords.Values.OrderByDescending(r => r.MarkedAt).First();
                vm.LastMarkedBy = latest.MarkedBy;
                vm.LastMarkedAt = latest.MarkedAt;
            }

            // Tạo các nút chọn nhanh các buổi học trong tuần của ngày đang chọn
            int diffToMonday = ((int)targetDate.DayOfWeek + 6) % 7;
            var weekStart = targetDate.AddDays(-diffToMonday);
            foreach (var bp in blueprint)
            {
                int dayOffset = bp.Day == DayOfWeek.Sunday ? 6 : ((int)bp.Day - 1);
                var d = weekStart.AddDays(dayOffset);
                bool taken = allCourseAttendance.Any(a => a.SessionDate.Date == d.Date && a.SlotIndex == bp.Slot);
                vm.WeeklyQuickPicks.Add(new ScheduledSessionQuickPick
                {
                    SessionDate = d,
                    SlotIndex = bp.Slot,
                    DayLabel = FormatDayShort(bp.Day),
                    Room = bp.Room,
                    IsTaken = taken,
                    IsSelected = d.Date == targetDate && bp.Slot == targetSlot
                });
            }

            // Danh sách sinh viên đã duyệt trong lớp
            var approvedEnrollments = courseDetails.Enrollments
                .Where(e => e.Status == EnrollmentStatus.Approved && e.Student != null)
                .OrderBy(e => e.Student!.StudentCode)
                .ToList();

            foreach (var enroll in approvedEnrollments)
            {
                var st = enroll.Student!;
                var studentHistory = allCourseAttendance.Where(a => a.StudentId == st.Id).ToList();
                bool hasSaved = sessionRecords.TryGetValue(st.Id, out var savedRec);

                vm.Students.Add(new StudentAttendanceRow
                {
                    StudentId = st.Id,
                    StudentCode = st.StudentCode,
                    FullName = st.FullName,
                    Email = st.Email,
                    Status = hasSaved ? savedRec!.Status : AttendanceRecordStatus.Present,
                    Note = hasSaved ? savedRec!.Note : null,
                    IsSaved = hasSaved,
                    TotalPresentSessions = studentHistory.Count(h => h.Status == AttendanceRecordStatus.Present),
                    TotalAbsentSessions = studentHistory.Count(h => h.Status == AttendanceRecordStatus.Absent),
                    TotalLateOrExcusedSessions = studentHistory.Count(h => h.Status == AttendanceRecordStatus.Late || h.Status == AttendanceRecordStatus.Excused)
                });
            }

            // Lịch sử các buổi đã điểm danh của lớp
            vm.RecentSessions = allCourseAttendance
                .GroupBy(a => new { Date = a.SessionDate.Date, a.SlotIndex })
                .OrderByDescending(g => g.Key.Date)
                .ThenByDescending(g => g.Key.SlotIndex)
                .Take(12)
                .Select(g =>
                {
                    var latest = g.OrderByDescending(x => x.MarkedAt).First();
                    return new AttendanceSessionHistoryItem
                    {
                        SessionDate = g.Key.Date,
                        SlotIndex = g.Key.SlotIndex,
                        SlotTimeLabel = _portalService.GetSlotTimeLabel(g.Key.SlotIndex),
                        PresentCount = g.Count(x => x.Status == AttendanceRecordStatus.Present),
                        AbsentCount = g.Count(x => x.Status == AttendanceRecordStatus.Absent),
                        LateCount = g.Count(x => x.Status == AttendanceRecordStatus.Late),
                        ExcusedCount = g.Count(x => x.Status == AttendanceRecordStatus.Excused),
                        MarkedBy = latest.MarkedBy,
                        LastMarkedAt = latest.MarkedAt
                    };
                })
                .ToList();
        }

        return View("Attendance", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Instructor},{UserRoles.Admin}")]
    public async Task<IActionResult> SaveAttendance(SaveCourseAttendanceInput input, CancellationToken ct)
    {
        var course = await _courseService.GetCourseDetailsAsync(input.CourseId);
        if (course == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy lớp học phần cần điểm danh.";
            return RedirectToAction(nameof(Attendance));
        }

        bool isAdmin = User.IsInRole(UserRoles.Admin);
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var allInstructors = await _instructorService.GetAllInstructorsAsync();
        var currentInstructor = allInstructors.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(email) &&
            i.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        if (!isAdmin && currentInstructor != null && course.InstructorId != currentInstructor.Id)
        {
            TempData["ErrorMessage"] = $"Bạn chỉ có quyền điểm danh cho các lớp học phần được phân công giảng dạy (môn {course.CourseCode} thuộc giảng viên khác).";
            return RedirectToAction(nameof(Attendance), new { courseId = input.CourseId, sessionDate = input.SessionDate.ToString("yyyy-MM-dd"), slot = input.SlotIndex });
        }

        var approvedStudentIds = course.Enrollments
            .Where(e => e.Status == EnrollmentStatus.Approved)
            .Select(e => e.StudentId)
            .ToHashSet();

        var validEntries = (input.Entries ?? new List<StudentAttendanceEntryInput>())
            .Where(e => approvedStudentIds.Contains(e.StudentId))
            .Select(e => (e.StudentId, AttendanceRecordStatus.Normalize(e.Status), e.Note))
            .ToList();

        string actorName = isAdmin
            ? "Phòng Đào tạo (Admin)"
            : (currentInstructor != null
                ? $"{currentInstructor.AcademicTitle} {currentInstructor.FullName}".Trim()
                : (User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Giảng viên"));

        var (success, message, _, absentCount, _, _) = await _portalService.SaveSessionAttendanceAsync(
            course.Id,
            input.SessionDate.Date,
            input.SlotIndex,
            actorName,
            validEntries);

        if (success && input.NotifyAbsentStudents && absentCount > 0)
        {
            var absentIds = validEntries
                .Where(e => e.Item2 == AttendanceRecordStatus.Absent)
                .Select(e => e.StudentId)
                .ToHashSet();

            var absentStudents = course.Enrollments
                .Where(e => e.Student != null && absentIds.Contains(e.StudentId))
                .Select(e => (e.Student!, (string?)$"{course.CourseCode} - {course.Title}"))
                .ToList();

            if (absentStudents.Count > 0)
            {
                var slotLabel = _portalService.GetSlotTimeLabel(input.SlotIndex);
                await _studentMail.SendBulkAdminLettersAsync(
                    absentStudents,
                    $"[TCM.EDU] Thông báo Vắng mặt buổi học {course.CourseCode} ngày {input.SessionDate:dd/MM/yyyy}",
                    $"Giảng viên {actorName} vừa cập nhật điểm danh học phần [{course.CourseCode}] {course.Title} buổi ngày {input.SessionDate:dd/MM/yyyy} ({slotLabel}). Trạng thái của bạn được ghi nhận là Vắng mặt. Nếu có lý do chính đáng hoặc nhầm lẫn, bạn có thể gửi đơn Khôi phục điểm danh tại mục Dịch vụ trực tuyến.",
                    $"Thông báo điểm danh từ {actorName}",
                    ct);
                message += $" Đã gửi thông báo nhắc vắng tới {absentStudents.Count} sinh viên.";
            }
        }

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Attendance), new
        {
            courseId = course.Id,
            sessionDate = input.SessionDate.ToString("yyyy-MM-dd"),
            slot = input.SlotIndex
        });
    }

    private async Task<StudentScheduleViewModel> BuildStudentScheduleViewModelAsync(int? year, int? week)
    {
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var allStudents = await _studentService.GetAllStudentsAsync();
        var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;

        var matchedStudent = allStudents.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(email) &&
            s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        Student? studentDetails = null;
        if (matchedStudent != null)
        {
            studentDetails = await _studentService.GetStudentDetailsAsync(matchedStudent.Id);
        }

        var today = DateTime.Today;
        int selectedYear = year ?? today.Year;
        var availableYears = new[] { today.Year - 1, today.Year, today.Year + 1 };
        if (!availableYears.Contains(selectedYear))
        {
            selectedYear = today.Year;
        }

        // Tạo danh sách đầy đủ các tuần (Thứ 2 -> Chủ nhật) trong năm được chọn
        var weeks = BuildWeeksOfYear(selectedYear);
        int defaultWeek = weeks.FirstOrDefault(w => today >= w.StartDate && today <= w.EndDate)?.WeekNumber ?? 1;
        int selectedWeek = (week.HasValue && weeks.Any(w => w.WeekNumber == week.Value)) ? week.Value : defaultWeek;
        var currentWeekOption = weeks.First(w => w.WeekNumber == selectedWeek);
        var weekStart = currentWeekOption.StartDate;

        var sessions = new List<ScheduleSessionItem>();
        var summaries = new List<EnrolledCourseScheduleSummary>();

        var activeEnrollments = (studentDetails?.Enrollments ?? new List<Enrollment>())
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .OrderBy(e => e.Course?.CourseCode)
            .ToList();

        var studentRecoveryRequests = studentDetails != null
            ? await _portalService.GetRecoveryRequestsByStudentAsync(studentDetails.Id)
            : Array.Empty<AttendanceRecoveryRequest>();

        foreach (var enrollment in activeEnrollments)
        {
            if (!allCourses.TryGetValue(enrollment.CourseId, out var course))
            {
                continue;
            }

            var instructorName = course.Instructor != null
                ? $"{course.Instructor.AcademicTitle} {course.Instructor.FullName}"
                : "Đang phân công";

            var courseSlots = _portalService.GetCourseWeeklyBlueprint(course);
            foreach (var bp in courseSlots)
            {
                int dayOffset = bp.Day == DayOfWeek.Sunday ? 6 : ((int)bp.Day - 1);
                var sessionDate = weekStart.AddDays(dayOffset);

                var attendanceState = studentDetails != null
                    ? _portalService.ResolveSessionAttendanceState(
                        studentDetails.Id, course, enrollment.Status, sessionDate, bp.Slot, studentRecoveryRequests)
                    : (enrollment.Status == EnrollmentStatus.Pending ? "Pending" : "NotYet");

                sessions.Add(new ScheduleSessionItem
                {
                    CourseId = course.Id,
                    CourseCode = course.CourseCode,
                    ClassCode = bp.ClassCode,
                    CourseTitle = course.Title,
                    Credits = course.Credits,
                    InstructorName = instructorName,
                    DayOfWeek = bp.Day,
                    SessionDate = sessionDate,
                    SlotIndex = bp.Slot,
                    Room = bp.Room,
                    SessionType = bp.Mode,
                    EnrollmentStatus = enrollment.Status,
                    AttendanceState = attendanceState
                });
            }

            summaries.Add(new EnrolledCourseScheduleSummary
            {
                CourseId = course.Id,
                CourseCode = course.CourseCode,
                CourseTitle = course.Title,
                Credits = course.Credits,
                InstructorName = instructorName,
                ScheduleText = string.Join(" · ", courseSlots.Select(s => $"{FormatDayShort(s.Day)} (Slot {s.Slot})")),
                RoomsText = string.Join(", ", courseSlots.Select(s => s.Room).Distinct()),
                Status = enrollment.Status
            });
        }

        return new StudentScheduleViewModel
        {
            CurrentStudent = studentDetails,
            SelectedYear = selectedYear,
            SelectedWeek = selectedWeek,
            WeekStart = weekStart,
            AvailableYears = availableYears,
            AvailableWeeks = weeks,
            Sessions = sessions,
            CourseSummaries = summaries
        };
    }

    private static List<WeekOption> BuildWeeksOfYear(int year)
    {
        var jan1 = new DateTime(year, 1, 1);
        int offsetToMonday = ((int)jan1.DayOfWeek + 6) % 7;
        var firstMonday = jan1.AddDays(-offsetToMonday);

        var result = new List<WeekOption>();
        var cursor = firstMonday;
        int weekNum = 1;
        while (cursor.Year <= year && (cursor.Year < year || cursor <= new DateTime(year, 12, 31)))
        {
            result.Add(new WeekOption
            {
                WeekNumber = weekNum++,
                StartDate = cursor,
                EndDate = cursor.AddDays(6)
            });
            cursor = cursor.AddDays(7);
        }
        return result;
    }

    private static string FormatDayShort(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "Thứ 2",
        DayOfWeek.Tuesday => "Thứ 3",
        DayOfWeek.Wednesday => "Thứ 4",
        DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6",
        DayOfWeek.Saturday => "Thứ 7",
        _ => "Chủ nhật"
    };

    public async Task<IActionResult> Details(int id)
    {
        var course = await _courseService.GetCourseDetailsAsync(id);
        if (course == null) return NotFound();

        await PopulateInstructorsDropDownListAsync(course.InstructorId);

        var allStudents = await _studentService.GetAllStudentsAsync();
        var enrolledStudentIds = course.Enrollments.Select(e => e.StudentId).ToHashSet();
        var availableStudents = allStudents
            .Where(s => !enrolledStudentIds.Contains(s.Id))
            .Select(s => new { s.Id, Display = $"{s.StudentCode} - {s.FullName}" });

        ViewBag.AvailableStudents = new SelectList(availableStudents, "Id", "Display");
        ViewBag.GradeClassifier = _gradeClassifier;

        var courseAttendance = await _portalService.GetAttendanceByCourseAsync(course.Id);
        var attendanceSummary = courseAttendance
            .GroupBy(a => a.StudentId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Present: g.Count(x => x.Status == AttendanceRecordStatus.Present),
                    Absent: g.Count(x => x.Status == AttendanceRecordStatus.Absent),
                    LateExcused: g.Count(x => x.Status == AttendanceRecordStatus.Late || x.Status == AttendanceRecordStatus.Excused)
                ));
        ViewBag.AttendanceSummaryByStudent = attendanceSummary;

        return View(course);
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Create()
    {
        await PopulateInstructorsDropDownListAsync();
        return View(new Course());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Create(Course course)
    {
        if (!ModelState.IsValid)
        {
            await PopulateInstructorsDropDownListAsync(course.InstructorId);
            return View(course);
        }

        var (success, errorMessage) = await _courseService.CreateCourseAsync(course);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            await PopulateInstructorsDropDownListAsync(course.InstructorId);
            return View(course);
        }

        TempData["SuccessMessage"] = "Thêm khóa học mới thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var course = await _courseService.GetCourseByIdAsync(id);
        if (course == null) return NotFound();

        await PopulateInstructorsDropDownListAsync(course.InstructorId);
        return View(course);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Edit(int id, Course course)
    {
        if (id != course.Id) return BadRequest();
        if (!ModelState.IsValid)
        {
            await PopulateInstructorsDropDownListAsync(course.InstructorId);
            return View(course);
        }

        var (success, errorMessage) = await _courseService.UpdateCourseAsync(course);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage!);
            await PopulateInstructorsDropDownListAsync(course.InstructorId);
            return View(course);
        }

        TempData["SuccessMessage"] = "Cập nhật khóa học thành công!";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var course = await _courseService.GetCourseDetailsAsync(id);
        if (course == null) return NotFound();

        return View(course);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _courseService.DeleteCourseAsync(id);
        TempData["SuccessMessage"] = "Đã xóa khóa học.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> AssignInstructor(int courseId, int? instructorId)
    {
        var (success, errorMessage) = await _courseService.AssignInstructorAsync(courseId, instructorId);
        if (!success)
        {
            TempData["ErrorMessage"] = errorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = instructorId.HasValue
                ? "Đã phân công giảng viên phụ trách khóa học!"
                : "Đã hủy phân công giảng viên cho khóa học.";
        }
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> EnrollStudent(int courseId, int studentId)
    {
        bool isAdmin = User.IsInRole(UserRoles.Admin);
        if (!isAdmin)
        {
            var student = await _studentService.GetStudentByIdAsync(studentId);
            var email = User.FindFirstValue(ClaimTypes.Email);
            if (student == null || string.IsNullOrWhiteSpace(email) ||
                !student.Email.Equals(email, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }
        var (success, errorMessage, _) = await _enrollmentService.EnrollStudentAsync(
            studentId,
            courseId,
            isStudentRequest: !isAdmin);

        if (!success)
        {
            TempData["ErrorMessage"] = errorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = "Đã ghi danh sinh viên vào khóa học (Đã xác nhận)!";
        }
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor}")]
    public async Task<IActionResult> UpdateGrade(int enrollmentId, int courseId, decimal? grade)
    {
        var (success, errorMessage) = await _enrollmentService.UpdateGradeAsync(enrollmentId, grade);
        if (!success)
        {
            TempData["ErrorMessage"] = errorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = "Đã cập nhật điểm học phần!";
        }
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
    public async Task<IActionResult> RemoveEnrollment(int enrollmentId, int courseId)
    {
        await _enrollmentService.RemoveEnrollmentAsync(enrollmentId);
        TempData["SuccessMessage"] = "Đã hủy đăng ký học phần của sinh viên.";
        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    private async Task PopulateInstructorsDropDownListAsync(object? selectedInstructor = null)
    {
        var instructors = await _instructorService.GetAllInstructorsAsync();
        var items = instructors.Select(i => new
        {
            i.Id,
            Display = $"{i.InstructorCode} - {i.AcademicTitle} {i.FullName} ({i.Department})"
        });
        ViewBag.InstructorId = new SelectList(items, "Id", "Display", selectedInstructor);
    }
}
