using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudentManagement.Models;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Controllers;

/// <summary>
/// [SRP &amp; DIP] Quản lý Dịch vụ trực tuyến (/OnlineServices), Lịch sử đăng ký (/OnlineServices/History)
/// và Xét duyệt đơn Dịch vụ trực tuyến cho Admin / Giảng viên (/OnlineServices/Manage).
/// </summary>
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Instructor},{UserRoles.Student}")]
public class OnlineServicesController : Controller
{
    private readonly IStudentService _studentService;
    private readonly ICourseService _courseService;
    private readonly IStudentPortalService _portalService;
    private readonly IWebHostEnvironment _env;

    public OnlineServicesController(
        IStudentService studentService,
        ICourseService courseService,
        IStudentPortalService portalService,
        IWebHostEnvironment env)
    {
        _studentService = studentService;
        _courseService = courseService;
        _portalService = portalService;
        _env = env;
    }

    /// <summary>
    /// Trang DANH SÁCH CÁC DỊCH VỤ TRỰC TUYẾN (12 dịch vụ chuẩn).
    /// Admin/Instructor sẽ được chuyển sang trang Quản lý &amp; Duyệt đơn dịch vụ.
    /// </summary>
    public async Task<IActionResult> Index(
        int page = 1,
        string? openService = null,
        int? courseId = null,
        DateTime? sessionDate = null,
        int? slot = null,
        string? room = null)
    {
        if (User.IsInRole(UserRoles.Instructor) && !User.IsInRole(UserRoles.Admin))
        {
            return RedirectToAction("Index", "AttendanceRecovery");
        }

        if (User.IsInRole(UserRoles.Admin))
        {
            return RedirectToAction(nameof(Manage));
        }

        const int pageSize = 12;
        var allServices = _portalService.GetOnlineServiceCatalog();
        int totalPages = Math.Max(1, (int)Math.Ceiling(allServices.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var student = await ResolveCurrentStudentAsync();
        var allCourses = (await _courseService.GetAllCoursesAsync()).OrderBy(c => c.CourseCode).ToList();
        var courseLookup = allCourses.ToDictionary(c => c.Id);

        var enrolledCourses = (student?.Enrollments ?? new List<Enrollment>())
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .Select(e => courseLookup.TryGetValue(e.CourseId, out var c) ? c : null)
            .Where(c => c != null)
            .Cast<Course>()
            .OrderBy(c => c.CourseCode)
            .ToList();

        var absentSessions = await BuildAbsentSessionsForStudentAsync(student, courseLookup);

        var vm = new OnlineServiceCatalogViewModel
        {
            CurrentStudent = student,
            Services = allServices.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            EnrolledCourses = enrolledCourses,
            AllCourses = allCourses,
            AbsentSessions = absentSessions,
            FeePerCredit = _portalService.DefaultFeePerCredit,
            CurrentPage = page,
            TotalPages = totalPages,
            AutoOpenServiceCode = openService,
            PrefillCourseId = courseId,
            PrefillSessionDate = sessionDate,
            PrefillSlot = slot,
            PrefillRoom = room
        };

        return View(vm);
    }

    /// <summary>
    /// Trang chuyên biệt KHÔI PHỤC ĐIỂM DANH (/OnlineServices/AttendanceRecoveryForm).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> AttendanceRecoveryForm(int? courseId = null, DateTime? sessionDate = null, int? slot = null)
    {
        var student = await ResolveCurrentStudentAsync();
        var options = await BuildAttendanceCourseOptionsAsync(student);

        var form = new AttendanceRecoveryPageInput
        {
            PhoneNumber = student?.PhoneNumber ?? string.Empty
        };

        if (courseId.HasValue && options.Any(o => o.CourseId == courseId.Value))
        {
            var matched = options.First(o => o.CourseId == courseId.Value);
            form.CourseId = matched.CourseId;
            form.ClassCode = matched.ClassCode;
            form.InstructorAccount = matched.InstructorAccount;
            form.InstructorName = matched.InstructorName;
            form.SessionDate = sessionDate?.ToString("yyyy-MM-dd")
                ?? matched.Dates.FirstOrDefault()?.IsoDate
                ?? DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");
            form.SlotIndex = slot is >= 1 and <= 6
                ? slot.Value
                : (matched.Dates.FirstOrDefault(d => d.IsoDate == form.SessionDate)?.DefaultSlot ?? 1);
        }

        var vm = new AttendanceRecoveryPageViewModel
        {
            CurrentStudent = student,
            ServicePeriod = "Fall 2026",
            StudentStatusLabel = "HD (Học đi)",
            AccountBalance = 0m,
            CourseOptions = options,
            Form = form
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> SubmitAttendanceRecovery(
        [Bind(Prefix = "Form")] AttendanceRecoveryPageInput input,
        IFormFile? attachment)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(AttendanceRecoveryForm));
        }

        if (!DateTime.TryParse(input.SessionDate, out var parsedSessionDate))
        {
            ModelState.AddModelError("Form.SessionDate", "Ngày xin điểm danh không hợp lệ.");
        }

        if (!ModelState.IsValid)
        {
            var options = await BuildAttendanceCourseOptionsAsync(student);
            var invalidVm = new AttendanceRecoveryPageViewModel
            {
                CurrentStudent = student,
                ServicePeriod = "Fall 2026",
                StudentStatusLabel = "HD (Học đi)",
                AccountBalance = 0m,
                CourseOptions = options,
                Form = input
            };
            return View(nameof(AttendanceRecoveryForm), invalidVm);
        }

        string? savedAttachment = null;
        if (attachment != null && attachment.Length > 0)
        {
            if (attachment.Length > 5 * 1024 * 1024)
            {
                ModelState.AddModelError(string.Empty, "Tài liệu đính kèm vượt quá giới hạn tối đa 5MB.");
                var options = await BuildAttendanceCourseOptionsAsync(student);
                return View(nameof(AttendanceRecoveryForm), new AttendanceRecoveryPageViewModel
                {
                    CurrentStudent = student,
                    CourseOptions = options,
                    Form = input
                });
            }

            var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "services");
            Directory.CreateDirectory(uploadsDir);
            var safeName = $"{DateTime.Now:yyyyMMddHHmmss}_{Path.GetFileName(attachment.FileName)}";
            var fullPath = Path.Combine(uploadsDir, safeName);
            await using (var fs = new FileStream(fullPath, FileMode.Create))
            {
                await attachment.CopyToAsync(fs);
            }
            savedAttachment = safeName;
        }

        var course = await _courseService.GetCourseByIdAsync(input.CourseId);
        var room = course != null
            ? (_portalService.GetCourseWeeklyBlueprint(course).FirstOrDefault(s => s.Slot == input.SlotIndex).Room ?? "Theo TKB")
            : "Theo TKB";

        var details = $"Lớp: {input.ClassCode} | Ngày: {parsedSessionDate:dd/MM/yyyy} | Slot {input.SlotIndex} | GV: {input.InstructorName} ({input.InstructorAccount}) | SĐT: {input.PhoneNumber.Trim()} | Lý do: {input.Reason.Trim()}";

        var req = new OnlineServiceRequest
        {
            StudentId = student.Id,
            ServiceCode = "ATTENDANCE_RECOVERY",
            ServiceName = "ĐĂNG KÝ KHÔI PHỤC ĐIỂM DANH",
            CourseId = input.CourseId,
            SessionDate = parsedSessionDate.Date,
            SlotIndex = input.SlotIndex,
            Room = room,
            Fee = 0m,
            Details = details,
            AttachmentName = savedAttachment
        };

        var (success, message, _) = await _portalService.CreateOnlineServiceRequestAsync(req);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(success ? nameof(History) : nameof(AttendanceRecoveryForm));
    }

    private async Task<IReadOnlyList<AttendanceCourseOption>> BuildAttendanceCourseOptionsAsync(Student? student)
    {
        var allCourses = (await _courseService.GetAllCoursesAsync()).OrderBy(c => c.CourseCode).ToList();
        var courseLookup = allCourses.ToDictionary(c => c.Id);
        var legacyRequests = student != null
            ? await _portalService.GetRecoveryRequestsByStudentAsync(student.Id)
            : Array.Empty<AttendanceRecoveryRequest>();

        var enrolledCourses = (student?.Enrollments ?? new List<Enrollment>())
            .Where(e => e.Status == EnrollmentStatus.Approved || e.Status == EnrollmentStatus.Pending)
            .Select(e => courseLookup.TryGetValue(e.CourseId, out var c) ? c : null)
            .Where(c => c != null)
            .Cast<Course>()
            .OrderBy(c => c.CourseCode)
            .ToList();

        if (enrolledCourses.Count == 0) enrolledCourses = allCourses;

        var today = DateTime.Today;
        var scanStart = today.AddDays(-21);
        var result = new List<AttendanceCourseOption>();

        foreach (var c in enrolledCourses)
        {
            var blueprint = _portalService.GetCourseWeeklyBlueprint(c);
            var classCode = blueprint.FirstOrDefault().ClassCode ?? $"TCM{c.Id:00}";
            var instEmail = c.Instructor?.Email ?? "daotao@tcm.edu.vn";
            var instAccount = instEmail.Contains('@') ? instEmail.Split('@')[0] : instEmail;
            var instName = c.Instructor != null
                ? $"{c.Instructor.AcademicTitle} {c.Instructor.FullName}".Trim()
                : "Đang phân công";

            var dateOptions = new List<AttendanceDateOption>();
            for (var d = today; d >= scanStart; d = d.AddDays(-1))
            {
                foreach (var bp in blueprint.Where(b => b.Day == d.DayOfWeek))
                {
                    if (d.Date == today && bp.Slot > 1) continue;
                    var state = student != null
                        ? _portalService.ResolveSessionAttendanceState(student.Id, c, EnrollmentStatus.Approved, d, bp.Slot, legacyRequests)
                        : "Attended";

                    bool isAbsent = state == "Absent";
                    var dayLabel = d.DayOfWeek switch
                    {
                        DayOfWeek.Monday => "Thứ 2",
                        DayOfWeek.Tuesday => "Thứ 3",
                        DayOfWeek.Wednesday => "Thứ 4",
                        DayOfWeek.Thursday => "Thứ 5",
                        DayOfWeek.Friday => "Thứ 6",
                        DayOfWeek.Saturday => "Thứ 7",
                        _ => "Chủ nhật"
                    };

                    if (!dateOptions.Any(x => x.IsoDate == d.ToString("yyyy-MM-dd") && x.DefaultSlot == bp.Slot))
                    {
                        dateOptions.Add(new AttendanceDateOption
                        {
                            IsoDate = d.ToString("yyyy-MM-dd"),
                            Label = isAbsent
                                ? $"{d:dd/MM/yyyy} ({dayLabel} - Vắng mặt · Slot {bp.Slot})"
                                : $"{d:dd/MM/yyyy} ({dayLabel} · Slot {bp.Slot})",
                            DefaultSlot = bp.Slot,
                            Room = bp.Room,
                            IsAbsent = isAbsent
                        });
                    }
                }
            }

            result.Add(new AttendanceCourseOption
            {
                CourseId = c.Id,
                CourseCode = c.CourseCode,
                CourseTitle = c.Title,
                ClassCode = classCode,
                InstructorAccount = instAccount,
                InstructorName = instName,
                Dates = dateOptions.OrderByDescending(x => x.IsAbsent).ThenByDescending(x => x.IsoDate).ToList()
            });
        }

        return result;
    }

    /// <summary>
    /// Trang chuyên biệt ĐĂNG KÝ XÁC NHẬN SINH VIÊN (/OnlineServices/StudentConfirmation).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> StudentConfirmation()
    {
        var student = await ResolveCurrentStudentAsync();
        var vm = new StudentConfirmationViewModel
        {
            CurrentStudent = student,
            ServicePeriod = "Fall 2026",
            StudentStatusLabel = "HD (Học đi)",
            AccountBalance = 0m,
            LegalEntity = "Trường",
            DefaultServiceFee = 20_000m,
            Form = new StudentConfirmationInput
            {
                PhoneNumber = student?.PhoneNumber ?? string.Empty
            }
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> SubmitStudentConfirmation(
        [Bind(Prefix = "Form")] StudentConfirmationInput input,
        IFormFile? attachment)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(StudentConfirmation));
        }

        if (!ModelState.IsValid)
        {
            var invalidVm = new StudentConfirmationViewModel
            {
                CurrentStudent = student,
                ServicePeriod = "Fall 2026",
                StudentStatusLabel = "HD (Học đi)",
                AccountBalance = 0m,
                LegalEntity = "Trường",
                DefaultServiceFee = ResolveConfirmationFee(input.ConfirmationType),
                Form = input
            };
            return View(nameof(StudentConfirmation), invalidVm);
        }

        string? savedAttachment = null;
        if (attachment != null && attachment.Length > 0)
        {
            if (attachment.Length > 5 * 1024 * 1024)
            {
                ModelState.AddModelError(string.Empty, "Tài liệu đính kèm vượt quá giới hạn tối đa 5MB.");
                var overVm = new StudentConfirmationViewModel
                {
                    CurrentStudent = student,
                    ServicePeriod = "Fall 2026",
                    StudentStatusLabel = "HD (Học đi)",
                    AccountBalance = 0m,
                    LegalEntity = "Trường",
                    DefaultServiceFee = ResolveConfirmationFee(input.ConfirmationType),
                    Form = input
                };
                return View(nameof(StudentConfirmation), overVm);
            }

            var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "services");
            Directory.CreateDirectory(uploadsDir);
            var safeName = $"{DateTime.Now:yyyyMMddHHmmss}_{Path.GetFileName(attachment.FileName)}";
            var fullPath = Path.Combine(uploadsDir, safeName);
            await using (var fs = new FileStream(fullPath, FileMode.Create))
            {
                await attachment.CopyToAsync(fs);
            }
            savedAttachment = safeName;
        }

        var fee = ResolveConfirmationFee(input.ConfirmationType);
        var detailsBuilder = new StringBuilder();
        detailsBuilder.Append($"Mục đích: {input.Purpose.Trim()}");
        detailsBuilder.Append($" | SĐT: {input.PhoneNumber.Trim()}");
        detailsBuilder.Append($" | Loại: {input.ConfirmationType.Trim()}");
        detailsBuilder.Append(" | Pháp nhân: Trường");
        detailsBuilder.Append($" | Nhận kết quả: {input.DeliveryMethod.Trim()}");
        if (!string.IsNullOrWhiteSpace(input.Description))
        {
            detailsBuilder.Append($" | Ghi chú: {input.Description.Trim()}");
        }

        var req = new OnlineServiceRequest
        {
            StudentId = student.Id,
            ServiceCode = "STUDENT_CONFIRMATION",
            ServiceName = "ĐĂNG KÝ XÁC NHẬN SINH VIÊN",
            Fee = fee,
            Details = detailsBuilder.ToString(),
            AttachmentName = savedAttachment
        };

        var (success, message, _) = await _portalService.CreateOnlineServiceRequestAsync(req);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(success ? nameof(History) : nameof(StudentConfirmation));
    }

    private static decimal ResolveConfirmationFee(string? confirmationType) =>
        !string.IsNullOrWhiteSpace(confirmationType) &&
        confirmationType.Contains("song ngữ", StringComparison.OrdinalIgnoreCase)
            ? 30_000m
            : 20_000m;

    /// <summary>
    /// Trang DỊCH VỤ ĐÃ ĐĂNG KÝ (Lịch sử đăng ký của sinh viên).
    /// </summary>
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> History(int page = 1)
    {
        const int pageSize = 10;
        var student = await ResolveCurrentStudentAsync();
        var allCourses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);
        var allRequests = student != null
            ? await _portalService.GetOnlineServicesByStudentAsync(student.Id)
            : Array.Empty<OnlineServiceRequest>();

        int totalPages = Math.Max(1, (int)Math.Ceiling(allRequests.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var vm = new OnlineServiceHistoryViewModel
        {
            CurrentStudent = student,
            Requests = allRequests.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            CourseLookup = allCourses,
            CurrentPage = page,
            TotalPages = totalPages,
            TotalCount = allRequests.Count,
            WaitingPaymentCount = allRequests.Count(r => r.Status == OnlineServiceStatus.WaitingPayment)
        };

        return View(vm);
    }

    /// <summary>
    /// Sinh viên gửi đơn đăng ký một trong 12 dịch vụ trực tuyến (có hỗ trợ đính kèm tệp minh chứng).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> Register(CreateOnlineServiceRequestInput input, IFormFile? attachment)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên gắn với tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        var def = _portalService.GetServiceDefinition(input.ServiceCode);
        if (def == null)
        {
            TempData["ErrorMessage"] = "Loại dịch vụ trực tuyến không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(input.Details) || input.Details.Trim().Length < 5)
        {
            TempData["ErrorMessage"] = "Vui lòng nhập đầy đủ nội dung / lý do đăng ký dịch vụ (tối thiểu 5 ký tự).";
            return RedirectToAction(nameof(Index), new { openService = def.Code });
        }

        Course? selectedCourse = null;
        if (input.CourseId.HasValue && input.CourseId.Value > 0)
        {
            selectedCourse = await _courseService.GetCourseByIdAsync(input.CourseId.Value);
        }

        if (def.RequiresCourse && selectedCourse == null)
        {
            TempData["ErrorMessage"] = $"Dịch vụ {def.Name} yêu cầu chọn học phần cụ thể.";
            return RedirectToAction(nameof(Index), new { openService = def.Code });
        }

        // Tính phí chuẩn theo quy định dịch vụ
        decimal calculatedFee = def.FeePerCredit && selectedCourse != null
            ? selectedCourse.Credits * _portalService.DefaultFeePerCredit
            : def.BaseFee;

        // Xử lý lưu tệp đính kèm thật (nếu sinh viên upload)
        string? savedAttachment = string.IsNullOrWhiteSpace(input.EvidenceNote) ? null : input.EvidenceNote.Trim();
        if (attachment != null && attachment.Length > 0)
        {
            if (attachment.Length > 5 * 1024 * 1024)
            {
                TempData["ErrorMessage"] = "Tệp đính kèm vượt quá giới hạn 5MB.";
                return RedirectToAction(nameof(Index), new { openService = def.Code });
            }

            var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "services");
            Directory.CreateDirectory(uploadsDir);
            var safeFileName = $"{DateTime.Now:yyyyMMddHHmmss}_{Path.GetFileName(attachment.FileName)}";
            var fullPath = Path.Combine(uploadsDir, safeFileName);
            await using (var fs = new FileStream(fullPath, FileMode.Create))
            {
                await attachment.CopyToAsync(fs);
            }
            savedAttachment = safeFileName;
        }

        var detailText = string.IsNullOrWhiteSpace(input.ExtraOption)
            ? input.Details.Trim()
            : $"[{input.ExtraOption.Trim()}] {input.Details.Trim()}";

        var req = new OnlineServiceRequest
        {
            StudentId = student.Id,
            ServiceCode = def.Code,
            ServiceName = def.Name,
            CourseId = selectedCourse?.Id,
            SessionDate = def.IsAttendanceRecovery ? input.SessionDate?.Date : null,
            SlotIndex = def.IsAttendanceRecovery ? input.SlotIndex : null,
            Room = def.IsAttendanceRecovery
                ? (string.IsNullOrWhiteSpace(input.Room) && selectedCourse != null
                    ? (_portalService.GetCourseWeeklyBlueprint(selectedCourse).FirstOrDefault(s => s.Slot == (input.SlotIndex ?? 1)).Room ?? "Theo TKB")
                    : input.Room?.Trim())
                : null,
            Fee = calculatedFee,
            Details = detailText,
            AttachmentName = savedAttachment
        };

        var (success, message, _) = await _portalService.CreateOnlineServiceRequestAsync(req);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(success ? nameof(History) : nameof(Index));
    }

    /// <summary>
    /// Thanh toán lệ phí cho đơn dịch vụ đang ở trạng thái Chờ thanh toán.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> PayFee(int requestId, string paymentMethod = "Chuyển khoản QR (VietQR)", string? returnTo = null)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên.";
            return RedirectToAction(nameof(History));
        }

        var (success, message) = await _portalService.PayOnlineServiceFeeAsync(requestId, student.Id, paymentMethod);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;

        if (string.Equals(returnTo, "Tuition", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Tuition");
        }
        return RedirectToAction(nameof(History));
    }

    /// <summary>
    /// Hủy đơn dịch vụ đang Chờ thanh toán hoặc Đang xử lý.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> Cancel(int requestId)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên.";
            return RedirectToAction(nameof(History));
        }

        var (success, message) = await _portalService.CancelOnlineServiceRequestAsync(requestId, student.Id);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(History));
    }

    /// <summary>
    /// Đánh giá mức độ hài lòng (1-5 sao + nhận xét) cho đơn dịch vụ đã hoàn thành.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Student)]
    public async Task<IActionResult> Rate(int requestId, int rating, string? comment)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy hồ sơ sinh viên.";
            return RedirectToAction(nameof(History));
        }

        var (success, message) = await _portalService.RateOnlineServiceRequestAsync(requestId, student.Id, rating, comment);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(History));
    }

    /// <summary>
    /// Tải xuống mẫu đơn Xác nhận sinh viên (dành cho dịch vụ #9).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> DownloadConfirmationTemplate()
    {
        var student = await ResolveCurrentStudentAsync();
        var sb = new StringBuilder();
        sb.AppendLine("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM");
        sb.AppendLine("Độc lập - Tự do - Hạnh phúc");
        sb.AppendLine("----------------------------------------");
        sb.AppendLine("ĐƠN ĐỀ NGHỊ XÁC NHẬN SINH VIÊN - TRƯỜNG ĐẠI HỌC TCM.EDU");
        sb.AppendLine();
        sb.AppendLine($"Họ và tên sinh viên: {student?.FullName ?? "................................"}");
        sb.AppendLine($"Mã số sinh viên:     {student?.StudentCode ?? "................................"}");
        sb.AppendLine($"Ngành đào tạo:       {student?.Major ?? "................................"}");
        sb.AppendLine($"Email liên hệ:       {student?.Email ?? "................................"}");
        sb.AppendLine("Mục đích xác nhận:   [ ] Vay vốn sinh viên   [ ] Tạm hoãn NVQS   [ ] Thực tập / Khác");
        sb.AppendLine("Ghi chú bổ sung:     .................................................................");
        sb.AppendLine();
        sb.AppendLine($"Ngày lập đơn: {DateTime.Today:dd/MM/yyyy}");
        sb.AppendLine("Người làm đơn (Ký và ghi rõ họ tên):");

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/plain; charset=utf-8", "Mau_Xac_Nhan_Sinh_Vien_TCM_EDU.txt");
    }

    /// <summary>
    /// [Admin] Trang tiếp nhận &amp; duyệt 11 Dịch vụ hành chính trực tuyến của sinh viên
    /// (Đơn Khôi phục điểm danh được xử lý tại luồng 2 cấp riêng: /AttendanceRecovery).
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Manage()
    {
        var all = await _portalService.GetAllOnlineServicesAsync();
        var students = (await _studentService.GetAllStudentsAsync()).ToDictionary(s => s.Id);
        var courses = (await _courseService.GetAllCoursesAsync()).ToDictionary(c => c.Id);

        var otherServices = all
            .Where(r => !r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var rows = otherServices.Select(r =>
        {
            students.TryGetValue(r.StudentId, out var st);
            Course? cr = r.CourseId.HasValue && courses.TryGetValue(r.CourseId.Value, out var found) ? found : null;
            return new AdminOnlineServiceRow
            {
                Request = r,
                StudentCode = st?.StudentCode ?? $"SV#{r.StudentId}",
                StudentName = st?.FullName ?? "Sinh viên",
                StudentEmail = st?.Email ?? string.Empty,
                CourseLabel = cr != null ? $"{cr.CourseCode} - {cr.Title}" : null
            };
        }).ToList();

        var vm = new AdminOnlineServiceManageViewModel
        {
            PendingRows = rows.Where(x => x.Request.Status == OnlineServiceStatus.Processing || x.Request.Status == OnlineServiceStatus.WaitingPayment).ToList(),
            ProcessedRows = rows.Where(x => x.Request.Status != OnlineServiceStatus.Processing && x.Request.Status != OnlineServiceStatus.WaitingPayment).ToList(),
            PendingAttendanceRecoveryCount = await _portalService.GetPendingAttendanceRecoveryCountForAdminAsync()
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Review(int requestId, bool approve, string? notificationMessage)
    {
        var (success, message) = await _portalService.ReviewOnlineServiceRequestAsync(requestId, approve, notificationMessage);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Manage));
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

    private async Task<IReadOnlyList<RecoverableSessionItem>> BuildAbsentSessionsForStudentAsync(
        Student? student,
        Dictionary<int, Course> courseLookup)
    {
        var absentSessions = new List<RecoverableSessionItem>();
        if (student == null) return absentSessions;

        var legacyRequests = await _portalService.GetRecoveryRequestsByStudentAsync(student.Id);
        var activeEnrollments = student.Enrollments
            .Where(e => e.Status == EnrollmentStatus.Approved)
            .OrderBy(e => e.Course?.CourseCode)
            .ToList();

        var today = DateTime.Today;
        var scanStart = today.AddDays(-27);

        foreach (var enrollment in activeEnrollments)
        {
            if (!courseLookup.TryGetValue(enrollment.CourseId, out var course)) continue;
            var blueprint = _portalService.GetCourseWeeklyBlueprint(course);
            var instructorName = course.Instructor != null
                ? $"{course.Instructor.AcademicTitle} {course.Instructor.FullName}"
                : "Đang phân công";

            for (var date = scanStart; date <= today; date = date.AddDays(1))
            {
                foreach (var bp in blueprint.Where(b => b.Day == date.DayOfWeek))
                {
                    var state = _portalService.ResolveSessionAttendanceState(
                        student.Id, course, enrollment.Status, date, bp.Slot, legacyRequests);

                    if (state == "Absent" || state == "PendingRecovery")
                    {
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
                            State = state
                        });
                    }
                }
            }
        }

        return absentSessions.OrderByDescending(s => s.SessionDate).ToList();
    }
}
