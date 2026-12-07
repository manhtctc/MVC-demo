using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP &amp; DIP] Quản lý Học phí trực tuyến của Sinh viên (/Tuition) và Tổng hợp thu học phí cho Quản trị viên.
/// </summary>
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Student}")]
public class TuitionController : Controller
{
    private readonly IStudentService _studentService;
    private readonly ICourseService _courseService;
    private readonly IEnrollmentService _enrollmentService;
    private readonly IStudentPortalService _portalService;

    public TuitionController(
        IStudentService studentService,
        ICourseService courseService,
        IEnrollmentService enrollmentService,
        IStudentPortalService portalService)
    {
        _studentService = studentService;
        _courseService = courseService;
        _enrollmentService = enrollmentService;
        _portalService = portalService;
    }

    public async Task<IActionResult> Index()
    {
        if (User.IsInRole(UserRoles.Admin))
        {
            var adminVm = await BuildAdminTuitionOverviewAsync();
            return View("AdminIndex", adminVm);
        }

        var studentVm = await BuildStudentTuitionViewModelAsync();
        return View(studentVm);
    }

    /// <summary>
    /// [Admin Only] Trang In Biên lai Thu Học phí &amp; Dịch vụ Điện tử (chuẩn khổ giấy A4, có con dấu đỏ).
    /// Sinh viên không có quyền truy cập chức năng in biên lai.
    /// Hỗ trợ in 1 biên lai cụ thể (?id=...) hoặc in tổng hợp toàn bộ giao dịch đã thanh toán của 1 sinh viên (?studentId=...).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Receipt(int? id = null, int? studentId = null)
    {
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var allPayments = await _portalService.GetAllTuitionPaymentsAsync();

        Student? student = null;
        IReadOnlyList<TuitionPayment> payments;

        if (id.HasValue)
        {
            var matchedTx = allPayments.FirstOrDefault(p => p.Id == id.Value);
            if (matchedTx == null) return NotFound();
            student = await _studentService.GetStudentDetailsAsync(matchedTx.StudentId);
            payments = new[] { matchedTx };
        }
        else if (studentId.HasValue)
        {
            student = await _studentService.GetStudentDetailsAsync(studentId.Value);
            payments = allPayments.Where(p => p.StudentId == studentId.Value && p.Status == TuitionStatus.Paid).ToList();
        }
        else
        {
            TempData["ErrorMessage"] = "Vui lòng chọn sinh viên hoặc giao dịch cần in biên lai.";
            return RedirectToAction(nameof(Index));
        }

        if (payments.Count == 0)
        {
            TempData["ErrorMessage"] = "Sinh viên chưa có giao dịch học phí nào đã thanh toán để in biên lai.";
            return RedirectToAction(nameof(Index));
        }

        var lines = payments
            .OrderBy(p => p.PaidAt ?? p.CreatedAt)
            .Select((tx, idx) =>
            {
                allCourses.TryGetValue(tx.CourseId, out var c);
                bool isService = tx.TransactionCode.StartsWith("TCM-DV-", StringComparison.OrdinalIgnoreCase) || c == null;
                var desc = c != null
                    ? $"{c.CourseCode} - {c.Title} ({c.Credits} tín chỉ)"
                    : (string.IsNullOrWhiteSpace(tx.Note) ? "Lệ phí dịch vụ trực tuyến" : tx.Note);

                return new TuitionReceiptLine
                {
                    Index = idx + 1,
                    TransactionCode = tx.TransactionCode,
                    Category = isService ? "Dịch vụ" : "Học phí",
                    Description = desc,
                    Semester = tx.Semester,
                    PaymentMethod = tx.PaymentMethod,
                    PaidAt = tx.PaidAt ?? tx.CreatedAt,
                    Amount = tx.Amount
                };
            })
            .ToList();

        var total = lines.Sum(l => l.Amount);
        var receiptNo = id.HasValue && lines.Count == 1
            ? lines[0].TransactionCode
            : $"BL-{student?.StudentCode ?? "SV"}-{DateTime.Now:yyyyMMddHHmm}";

        var vm = new TuitionReceiptViewModel
        {
            CurrentStudent = student,
            ReceiptNumber = receiptNo,
            Semester = _portalService.CurrentSemester,
            IssuedAt = DateTime.Now,
            IsSingleReceipt = id.HasValue,
            Lines = lines,
            TotalInWords = ConvertVndToVietnameseWords((long)Math.Round(total))
        };

        return View(vm);
    }

    private static string ConvertVndToVietnameseWords(long number)
    {
        if (number <= 0) return "Không đồng";
        string[] digits = { "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín" };
        string[] units = { "", "nghìn", "triệu", "tỷ" };

        string ReadThree(int n, bool full)
        {
            int tram = n / 100;
            int chuc = (n % 100) / 10;
            int donvi = n % 10;
            var parts = new List<string>();

            if (tram > 0 || full)
            {
                parts.Add($"{digits[tram]} trăm");
            }
            if (chuc > 1)
            {
                parts.Add($"{digits[chuc]} mươi");
                if (donvi == 1) parts.Add("mốt");
                else if (donvi == 5) parts.Add("lăm");
                else if (donvi > 0) parts.Add(digits[donvi]);
            }
            else if (chuc == 1)
            {
                parts.Add("mười");
                if (donvi == 5) parts.Add("lăm");
                else if (donvi > 0) parts.Add(digits[donvi]);
            }
            else if (donvi > 0)
            {
                if (tram > 0 || full) parts.Add("lẻ");
                parts.Add(digits[donvi]);
            }
            return string.Join(" ", parts);
        }

        var groups = new List<int>();
        long temp = number;
        while (temp > 0)
        {
            groups.Add((int)(temp % 1000));
            temp /= 1000;
        }

        var words = new List<string>();
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i] == 0) continue;
            bool full = i < groups.Count - 1;
            var chunk = ReadThree(groups[i], full);
            if (!string.IsNullOrEmpty(chunk))
            {
                words.Add(string.IsNullOrEmpty(units[i]) ? chunk : $"{chunk} {units[i]}");
            }
        }

        var sentence = string.Join(" ", words).Trim() + " đồng chẵn";
        return char.ToUpper(sentence[0]) + sentence[1..];
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> PayCourse(int courseId, string paymentMethod = "Chuyển khoản QR", string? note = null)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        var course = await _courseService.GetCourseByIdAsync(courseId);
        if (course == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy học phần cần thanh toán.";
            return RedirectToAction(nameof(Index));
        }

        var enrollment = student.Enrollments.FirstOrDefault(e =>
            e.CourseId == courseId &&
            (e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending));

        if (enrollment == null)
        {
            TempData["ErrorMessage"] = "Bạn chưa đăng ký học phần này nên không thể thanh toán.";
            return RedirectToAction(nameof(Index));
        }

        var amount = course.Credits * _portalService.DefaultFeePerCredit;
        var (success, message, _) = await _portalService.PayCourseTuitionAsync(
            student.Id, courseId, amount, paymentMethod, note);

        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> PayAll(string paymentMethod = "Chuyển khoản QR")
    {
        var vm = await BuildStudentTuitionViewModelAsync();
        if (vm.CurrentStudent == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        var unpaid = vm.Items
            .Where(i => i.PaymentStatus != TuitionStatus.Paid)
            .Select(i => (i.CourseId, i.Amount))
            .ToList();

        int paidTotal = 0;
        if (unpaid.Count > 0)
        {
            var (okCourses, _, cnt) = await _portalService.PayAllRemainingTuitionAsync(
                vm.CurrentStudent.Id, unpaid, paymentMethod);
            if (okCourses) paidTotal += cnt;
        }

        foreach (var debt in vm.PendingServiceDebts)
        {
            var (okDebt, _) = await _portalService.PayOnlineServiceFeeAsync(debt.Id, vm.CurrentStudent.Id, paymentMethod);
            if (okDebt) paidTotal++;
        }

        TempData[paidTotal > 0 ? "SuccessMessage" : "ErrorMessage"] = paidTotal > 0
            ? $"Đã thanh toán thành công toàn bộ {paidTotal} khoản học phí & dịch vụ trực tuyến!"
            : "Bạn không còn khoản công nợ nào cần thanh toán.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ConfirmCashPayment(int studentId, int courseId)
    {
        var course = await _courseService.GetCourseByIdAsync(courseId);
        if (course == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy học phần.";
            return RedirectToAction(nameof(Index));
        }

        var amount = course.Credits * _portalService.DefaultFeePerCredit;
        var (success, message, _) = await _portalService.PayCourseTuitionAsync(
            studentId, courseId, amount, "Nộp trực tiếp tại Phòng Tài vụ", "Admin xác nhận đã thu học phí");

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

    private async Task<StudentTuitionViewModel> BuildStudentTuitionViewModelAsync()
    {
        var student = await ResolveCurrentStudentAsync();
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var payments = student != null
            ? await _portalService.GetTuitionPaymentsByStudentAsync(student.Id)
            : Array.Empty<TuitionPayment>();
        var pendingServiceDebts = student != null
            ? (await _portalService.GetOnlineServicesByStudentAsync(student.Id))
                .Where(s => s.Status == OnlineServiceStatus.WaitingPayment && s.Fee > 0m)
                .ToList()
            : new List<OnlineServiceRequest>();

        var paymentByCourse = payments
            .Where(p => p.Status == TuitionStatus.Paid)
            .GroupBy(p => p.CourseId)
            .ToDictionary(g => g.Key, g => g.First());

        var deadline = new DateTime(DateTime.Today.Year, DateTime.Today.Month, DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month));
        var items = new List<TuitionCourseItem>();

        var activeEnrollments = (student?.Enrollments ?? new List<Enrollment>())
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .OrderBy(e => e.Course?.CourseCode)
            .ToList();

        foreach (var e in activeEnrollments)
        {
            if (!allCourses.TryGetValue(e.CourseId, out var course)) continue;
            paymentByCourse.TryGetValue(course.Id, out var paidRecord);

            items.Add(new TuitionCourseItem
            {
                CourseId = course.Id,
                CourseCode = course.CourseCode,
                CourseTitle = course.Title,
                Credits = course.Credits,
                UnitPrice = _portalService.DefaultFeePerCredit,
                EnrollmentStatus = e.Status,
                PaymentStatus = paidRecord != null ? TuitionStatus.Paid : TuitionStatus.Unpaid,
                PaymentMethod = paidRecord?.PaymentMethod,
                TransactionCode = paidRecord?.TransactionCode,
                PaidAt = paidRecord?.PaidAt,
                DueDate = deadline
            });
        }

        return new StudentTuitionViewModel
        {
            CurrentStudent = student,
            Semester = _portalService.CurrentSemester,
            FeePerCredit = _portalService.DefaultFeePerCredit,
            PaymentDeadline = deadline,
            Items = items,
            PendingServiceDebts = pendingServiceDebts,
            Transactions = payments,
            CourseLookup = allCourses
        };
    }

    private async Task<AdminTuitionOverviewViewModel> BuildAdminTuitionOverviewAsync()
    {
        var allEnrollments = (await _enrollmentService.GetAllEnrollmentsAsync())
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .ToList();
        var allPayments = await _portalService.GetAllTuitionPaymentsAsync();

        var paidLookup = allPayments
            .Where(p => p.Status == TuitionStatus.Paid)
            .GroupBy(p => (p.StudentId, p.CourseId))
            .ToDictionary(g => g.Key, g => g.First());

        var rows = new List<AdminTuitionRow>();
        foreach (var e in allEnrollments.OrderBy(x => x.Student?.StudentCode).ThenBy(x => x.Course?.CourseCode))
        {
            if (e.Student == null || e.Course == null) continue;
            paidLookup.TryGetValue((e.StudentId, e.CourseId), out var paid);

            rows.Add(new AdminTuitionRow
            {
                PaymentId = paid?.Id,
                StudentId = e.StudentId,
                StudentCode = e.Student.StudentCode,
                StudentName = e.Student.FullName,
                CourseId = e.CourseId,
                CourseCode = e.Course.CourseCode,
                CourseTitle = e.Course.Title,
                Credits = e.Course.Credits,
                Amount = e.Course.Credits * _portalService.DefaultFeePerCredit,
                PaymentStatus = paid != null ? TuitionStatus.Paid : TuitionStatus.Unpaid,
                PaymentMethod = paid?.PaymentMethod,
                TransactionCode = paid?.TransactionCode,
                PaidAt = paid?.PaidAt
            });
        }

        return new AdminTuitionOverviewViewModel
        {
            Semester = _portalService.CurrentSemester,
            FeePerCredit = _portalService.DefaultFeePerCredit,
            Rows = rows
        };
    }
}
