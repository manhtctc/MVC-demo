using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// HomeController điều phối 3 giao diện theo vai trò:
/// - Chưa đăng nhập: PublicHome (Trang giới thiệu &amp; tuyển sinh đại học TCM.EDU).
/// - Student: StudentOverview (Cổng thông tin sinh viên).
/// - Admin / Instructor: Dashboard quản trị đào tạo, chấm điểm, học phí &amp; dịch vụ trực tuyến.
/// </summary>
[Authorize]
public class HomeController : Controller
{
    private readonly IReadRepository<Student> _studentReader;
    private readonly IReadRepository<Instructor> _instructorReader;
    private readonly IReadRepository<Course> _courseReader;
    private readonly IReadRepository<Enrollment> _enrollmentReader;
    private readonly IStudentPortalService _portalService;
    private readonly StudentAccountMail _studentMail;
    private readonly IConfiguration _configuration;

    public HomeController(
        IReadRepository<Student> studentReader,
        IReadRepository<Instructor> instructorReader,
        IReadRepository<Course> courseReader,
        IReadRepository<Enrollment> enrollmentReader,
        IStudentPortalService portalService,
        StudentAccountMail studentMail,
        IConfiguration configuration)
    {
        _studentReader = studentReader;
        _instructorReader = instructorReader;
        _courseReader = courseReader;
        _enrollmentReader = enrollmentReader;
        _portalService = portalService;
        _studentMail = studentMail;
        _configuration = configuration;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index()
    {
        var storageProvider = _configuration.GetValue<string>("StorageProvider") ?? "Csv";
        var vm = new DashboardViewModel
        {
            StorageMode = storageProvider,
            CurrentSemester = _portalService.CurrentSemester
        };

        List<Student> students = new();
        List<Instructor> instructors = new();
        List<Course> courses = new();
        List<Enrollment> enrollments = new();

        try
        {
            students = (await _studentReader.GetAllAsync()).ToList();
            instructors = (await _instructorReader.GetAllAsync()).ToList();
            courses = (await _courseReader.GetAllAsync()).ToList();
            enrollments = (await _enrollmentReader.GetAllAsync()).ToList();

            vm.TotalStudents = students.Count;
            vm.TotalInstructors = instructors.Count;
            vm.TotalCourses = courses.Count;
            vm.TotalEnrollments = enrollments.Count;

            var people = new List<Person>();
            people.AddRange(instructors);
            people.AddRange(students);
            vm.DirectoryPeople = people;
            vm.FeaturedCourses = courses;
        }
        catch (Exception ex)
        {
            vm.DatabaseConnected = false;
            vm.DatabaseError = ex.Message;
        }

        // Chưa đăng nhập -> Trang Giới thiệu Công khai
        if (User.Identity?.IsAuthenticated != true)
        {
            return View("PublicHome", vm);
        }

        // Sinh viên -> Cổng Thông tin Sinh viên
        if (User.IsInRole(UserRoles.Student) && !User.IsInRole(UserRoles.Admin) && !User.IsInRole(UserRoles.Instructor))
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            var currentStudent = students.FirstOrDefault(s =>
                !string.IsNullOrWhiteSpace(email) &&
                s.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

            var studentLetters = _studentMail.GetRecordsForStudent(email, currentStudent?.StudentCode);
            ViewBag.CurrentStudentId = currentStudent?.Id;
            ViewBag.CurrentStudentName = currentStudent?.FullName ?? User.FindFirstValue("FullName") ?? User.Identity?.Name ?? "Sinh viên";
            ViewBag.CurrentStudentCode = currentStudent?.StudentCode ?? "SV";
            ViewBag.StudentLetters = studentLetters.Take(4).ToList();
            ViewBag.TotalLetterCount = studentLetters.Count;
            ViewBag.UnreadLetterCount = studentLetters.Count(l => !l.IsReadByStudent);
            return View("StudentOverview", vm);
        }

        // Admin / Instructor -> Nạp dữ liệu điều hành thực tế
        await PopulateStaffDashboardAsync(vm, students, instructors, courses, enrollments);
        return View(vm);
    }

    private async Task PopulateStaffDashboardAsync(
        DashboardViewModel vm,
        List<Student> students,
        List<Instructor> instructors,
        List<Course> courses,
        List<Enrollment> enrollments)
    {
        var studentMap = students.ToDictionary(s => s.Id);
        var instructorMap = instructors.ToDictionary(i => i.Id);
        var courseMap = courses.ToDictionary(c => c.Id);

        var myEmail = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var currentInstructor = instructors.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(myEmail) &&
            i.Email.Equals(myEmail, StringComparison.OrdinalIgnoreCase));
        vm.CurrentInstructorName = currentInstructor != null
            ? $"{currentInstructor.AcademicTitle} {currentInstructor.FullName}".Trim()
            : User.FindFirstValue("FullName") ?? User.Identity?.Name;

        // 1. Ghi danh chờ duyệt
        var pendingEnrollments = enrollments
            .Where(e => e.Status == EnrollmentStatus.Pending)
            .OrderByDescending(e => e.EnrollmentDate)
            .ToList();
        vm.PendingEnrollmentsCount = pendingEnrollments.Count;
        vm.PendingEnrollments = pendingEnrollments.Take(5).Select(e =>
        {
            studentMap.TryGetValue(e.StudentId, out var st);
            courseMap.TryGetValue(e.CourseId, out var cr);
            return new PendingEnrollmentDashboardItem
            {
                EnrollmentId = e.Id,
                StudentCode = st?.StudentCode ?? $"SV#{e.StudentId}",
                StudentName = st?.FullName ?? "Sinh viên",
                CourseCode = cr?.CourseCode ?? $"HP#{e.CourseId}",
                CourseTitle = cr?.Title ?? "Học phần",
                EnrollmentDate = e.EnrollmentDate
            };
        }).ToList();

        // 2. Tiến độ giảng dạy & chấm điểm theo từng học phần
        var progressList = courses.OrderBy(c => c.CourseCode).Select(c =>
        {
            var inst = c.InstructorId.HasValue && instructorMap.TryGetValue(c.InstructorId.Value, out var foundInst)
                ? foundInst
                : null;
            var courseEnrolls = enrollments
                .Where(e => e.CourseId == c.Id && e.Status == EnrollmentStatus.Approved)
                .ToList();
            var graded = courseEnrolls.Where(e => e.Grade.HasValue).ToList();

            return new CourseProgressSummary
            {
                CourseId = c.Id,
                CourseCode = c.CourseCode,
                CourseTitle = c.Title,
                Credits = c.Credits,
                InstructorName = inst != null ? $"{inst.AcademicTitle} {inst.FullName}".Trim() : "Chưa phân công",
                IsAssignedToCurrentInstructor = currentInstructor != null && c.InstructorId == currentInstructor.Id,
                ApprovedStudents = courseEnrolls.Count,
                GradedStudents = graded.Count,
                AverageGrade = graded.Count > 0 ? Math.Round(graded.Average(e => e.Grade!.Value), 2) : null
            };
        }).ToList();

        // Với Giảng viên, đưa các học phần mình phụ trách lên đầu
        if (User.IsInRole(UserRoles.Instructor) && !User.IsInRole(UserRoles.Admin))
        {
            progressList = progressList
                .OrderByDescending(p => p.IsAssignedToCurrentInstructor)
                .ThenBy(p => p.CourseCode)
                .ToList();

            var myCourses = courses.Where(c => currentInstructor != null && c.InstructorId == currentInstructor.Id).ToList();
            var myCourseIds = myCourses.Select(c => c.Id).ToHashSet();
            var myEnrolls = enrollments.Where(e => myCourseIds.Contains(e.CourseId) && e.Status == EnrollmentStatus.Approved).ToList();
            var myGraded = myEnrolls.Where(e => e.Grade.HasValue).ToList();

            vm.InstructorCourseCount = myCourses.Count;
            vm.InstructorStudentCount = myEnrolls.Select(e => e.StudentId).Distinct().Count();
            vm.InstructorGradedCount = myGraded.Count;
            vm.InstructorUngradedCount = Math.Max(0, myEnrolls.Count - myGraded.Count);
            vm.InstructorPassedCount = myGraded.Count(e => e.Grade!.Value >= 5.0m);

            var scheduleItems = new List<InstructorWeeklySlotItem>();
            foreach (var c in myCourses)
            {
                foreach (var bp in _portalService.GetCourseWeeklyBlueprint(c))
                {
                    int dayOrder = bp.Day == DayOfWeek.Sunday ? 7 : (int)bp.Day;
                    scheduleItems.Add(new InstructorWeeklySlotItem
                    {
                        DayLabel = bp.Day switch
                        {
                            DayOfWeek.Monday => "Thứ 2",
                            DayOfWeek.Tuesday => "Thứ 3",
                            DayOfWeek.Wednesday => "Thứ 4",
                            DayOfWeek.Thursday => "Thứ 5",
                            DayOfWeek.Friday => "Thứ 6",
                            DayOfWeek.Saturday => "Thứ 7",
                            _ => "Chủ nhật"
                        },
                        DayOrder = dayOrder,
                        SlotIndex = bp.Slot,
                        SlotTime = _portalService.GetSlotTimeLabel(bp.Slot),
                        CourseCode = c.CourseCode,
                        CourseTitle = c.Title,
                        ClassCode = bp.ClassCode,
                        Room = bp.Room
                    });
                }
            }
            vm.InstructorSchedule = scheduleItems.OrderBy(s => s.DayOrder).ThenBy(s => s.SlotIndex).ToList();
        }
        vm.CourseProgressList = progressList;

        // 3. Dịch vụ trực tuyến & Khôi phục điểm danh (phân tách chuẩn theo vai trò)
        bool isInstructorOnly = User.IsInRole(UserRoles.Instructor) && !User.IsInRole(UserRoles.Admin);
        var scopeCourseIds = isInstructorOnly && currentInstructor != null
            ? courses.Where(c => c.InstructorId == currentInstructor.Id).Select(c => c.Id).ToHashSet()
            : courses.Select(c => c.Id).ToHashSet();

        var allServicesRaw = await _portalService.GetAllOnlineServicesAsync();
        var scopedServices = isInstructorOnly
            ? allServicesRaw
                .Where(s => s.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase)
                         && s.CourseId.HasValue && scopeCourseIds.Contains(s.CourseId.Value))
                .ToList()
            : allServicesRaw.ToList();

        vm.TotalServicesCount = scopedServices.Count;
        vm.ClosedServicesCount = scopedServices.Count(s => s.Status == OnlineServiceStatus.Closed);
        int waitingInstructorCount = scopedServices.Count(s => s.Status == OnlineServiceStatus.Processing);
        int waitingAdminCount = scopedServices.Count(s => s.Status == OnlineServiceStatus.InstructorConfirmed);
        vm.WaitingPaymentServicesCount = scopedServices.Count(s => s.Status == OnlineServiceStatus.WaitingPayment);
        vm.PendingOnlineServicesCount = isInstructorOnly
            ? waitingInstructorCount
            : (waitingInstructorCount + waitingAdminCount);

        int rejectedOrCanceledCount = Math.Max(0, scopedServices.Count - vm.ClosedServicesCount - waitingInstructorCount - waitingAdminCount - vm.WaitingPaymentServicesCount);

        double svcTotal = Math.Max(1, scopedServices.Count);
        vm.ServiceStatusDistribution = isInstructorOnly
            ? new List<ChartSegmentItem>
            {
                new() { Label = "Đã khôi phục (Close)", Count = vm.ClosedServicesCount, Percent = Math.Round(vm.ClosedServicesCount * 100.0 / svcTotal, 1), Color = "#10b981" },
                new() { Label = "Chờ GV xác nhận", Count = waitingInstructorCount, Percent = Math.Round(waitingInstructorCount * 100.0 / svcTotal, 1), Color = "#f59e0b" },
                new() { Label = "GV đã xác nhận · Chờ Admin", Count = waitingAdminCount, Percent = Math.Round(waitingAdminCount * 100.0 / svcTotal, 1), Color = "#2563eb" },
                new() { Label = "Từ chối / Hủy", Count = rejectedOrCanceledCount, Percent = Math.Round(rejectedOrCanceledCount * 100.0 / svcTotal, 1), Color = "#94a3b8" }
            }
            : new List<ChartSegmentItem>
            {
                new() { Label = "Hoàn tất (Close)", Count = vm.ClosedServicesCount, Percent = Math.Round(vm.ClosedServicesCount * 100.0 / svcTotal, 1), Color = "#10b981" },
                new() { Label = "Chờ duyệt / GV xác nhận", Count = waitingInstructorCount + waitingAdminCount, Percent = Math.Round((waitingInstructorCount + waitingAdminCount) * 100.0 / svcTotal, 1), Color = "#2563eb" },
                new() { Label = "Chờ đóng phí", Count = vm.WaitingPaymentServicesCount, Percent = Math.Round(vm.WaitingPaymentServicesCount * 100.0 / svcTotal, 1), Color = "#f59e0b" },
                new() { Label = "Từ chối / Hủy", Count = rejectedOrCanceledCount, Percent = Math.Round(rejectedOrCanceledCount * 100.0 / svcTotal, 1), Color = "#94a3b8" }
            };

        vm.RecentServices = scopedServices.Take(5).Select(s =>
        {
            studentMap.TryGetValue(s.StudentId, out var st);
            return new RecentServiceDashboardItem
            {
                RequestId = s.Id,
                OrderCode = s.OrderCode,
                StudentCode = st?.StudentCode ?? $"SV#{s.StudentId}",
                StudentName = st?.FullName ?? "Sinh viên",
                ServiceName = s.ServiceName,
                Status = s.Status,
                CreatedAt = s.CreatedAt
            };
        }).ToList();

        // 3b. Sơ đồ Cơ cấu Học lực (theo toàn trường với Admin, theo lớp phụ trách với Giảng viên)

        var scopeApproved = enrollments
            .Where(e => scopeCourseIds.Contains(e.CourseId) && e.Status == EnrollmentStatus.Approved)
            .ToList();
        var scopeGraded = scopeApproved.Where(e => e.Grade.HasValue).ToList();

        vm.OverallAverageGrade = scopeGraded.Count > 0 ? Math.Round(scopeGraded.Average(e => e.Grade!.Value), 2) : null;
        vm.OverallPassRatePercent = scopeGraded.Count > 0
            ? (int)Math.Round(scopeGraded.Count(e => e.Grade!.Value >= 5.0m) * 100.0 / scopeGraded.Count)
            : 0;

        int cntExcellent = scopeGraded.Count(e => e.Grade!.Value >= 8.0m);
        int cntGood = scopeGraded.Count(e => e.Grade!.Value >= 6.5m && e.Grade!.Value < 8.0m);
        int cntAverage = scopeGraded.Count(e => e.Grade!.Value >= 5.0m && e.Grade!.Value < 6.5m);
        int cntFail = scopeGraded.Count(e => e.Grade!.Value < 5.0m);
        int cntUngraded = Math.Max(0, scopeApproved.Count - scopeGraded.Count);
        double gradeTotal = Math.Max(1, scopeApproved.Count);

        vm.GradeDistribution = new List<ChartSegmentItem>
        {
            new() { Label = "Giỏi / Xuất sắc (≥ 8.0)", Count = cntExcellent, Percent = Math.Round(cntExcellent * 100.0 / gradeTotal, 1), Color = "#10b981" },
            new() { Label = "Khá (6.5 – 7.9)", Count = cntGood, Percent = Math.Round(cntGood * 100.0 / gradeTotal, 1), Color = "#2563eb" },
            new() { Label = "Trung bình (5.0 – 6.4)", Count = cntAverage, Percent = Math.Round(cntAverage * 100.0 / gradeTotal, 1), Color = "#f59e0b" },
            new() { Label = "Chưa đạt (< 5.0)", Count = cntFail, Percent = Math.Round(cntFail * 100.0 / gradeTotal, 1), Color = "#ef4444" },
            new() { Label = "Chưa chấm điểm", Count = cntUngraded, Percent = Math.Round(cntUngraded * 100.0 / gradeTotal, 1), Color = "#cbd5e1" }
        };

        // 3c. Sơ đồ Cơ cấu Sinh viên theo Ngành học
        var majorPalette = new[] { "#1d4ed8", "#0ea5e9", "#10b981", "#8b5cf6", "#f59e0b", "#ec4899" };
        double studentTotal = Math.Max(1, students.Count);
        vm.MajorDistribution = students
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Major) ? "Chưa phân ngành" : s.Major.Trim())
            .OrderByDescending(g => g.Count())
            .Select((g, idx) => new ChartSegmentItem
            {
                Label = g.Key,
                Count = g.Count(),
                Percent = Math.Round(g.Count() * 100.0 / studentTotal, 1),
                Color = majorPalette[idx % majorPalette.Length]
            })
            .ToList();

        // 4. Tổng hợp Học phí & Biên lai gần nhất (cho Admin)
        var allPayments = await _portalService.GetAllTuitionPaymentsAsync();
        var activeEnrolls = enrollments
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .ToList();

        decimal expected = 0m;
        foreach (var e in activeEnrolls)
        {
            if (courseMap.TryGetValue(e.CourseId, out var cr))
            {
                expected += cr.Credits * _portalService.DefaultFeePerCredit;
            }
        }

        var paidLookup = allPayments
            .Where(p => p.Status == TuitionStatus.Paid)
            .ToList();

        decimal collectedCourses = 0m;
        foreach (var e in activeEnrolls)
        {
            if (courseMap.TryGetValue(e.CourseId, out var cr) &&
                paidLookup.Any(p => p.StudentId == e.StudentId && p.CourseId == e.CourseId))
            {
                collectedCourses += cr.Credits * _portalService.DefaultFeePerCredit;
            }
        }

        vm.TuitionExpected = expected;
        vm.TuitionCollected = collectedCourses;
        vm.RecentPayments = paidLookup
            .OrderByDescending(p => p.PaidAt ?? p.CreatedAt)
            .Take(4)
            .Select(p =>
            {
                studentMap.TryGetValue(p.StudentId, out var st);
                courseMap.TryGetValue(p.CourseId, out var cr);
                return new RecentPaymentDashboardItem
                {
                    PaymentId = p.Id,
                    TransactionCode = p.TransactionCode,
                    StudentCode = st?.StudentCode ?? $"SV#{p.StudentId}",
                    StudentName = st?.FullName ?? "Sinh viên",
                    Description = cr != null ? $"{cr.CourseCode} - {cr.Title}" : (p.Note ?? "Dịch vụ trực tuyến"),
                    Amount = p.Amount,
                    PaidAt = p.PaidAt ?? p.CreatedAt
                };
            }).ToList();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
