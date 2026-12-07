using System.Globalization;
using StudentManagement.Models;
using StudentManagement.Repositories.Csv;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Services;

/// <summary>
/// [SRP] Quản lý dữ liệu Học phí (tuition_payments.csv), Khôi phục điểm danh (attendance_recoveries.csv)
/// và Dịch vụ trực tuyến (online_services.csv). Thread-safe, tự động lưu bền vững ra CSV.
/// </summary>
public class StudentPortalService : IStudentPortalService
{
    public decimal DefaultFeePerCredit => 680_000m;
    public string CurrentSemester => "HK1 2026-2027";

    private readonly object _syncLock = new();
    private readonly string _tuitionPath;
    private readonly string _recoveryPath;
    private readonly string _onlineServicePath;
    private readonly string _attendancePath;

    private readonly List<TuitionPayment> _tuitionPayments = new();
    private readonly List<AttendanceRecoveryRequest> _recoveryRequests = new();
    private readonly List<OnlineServiceRequest> _onlineServices = new();
    private readonly List<AttendanceRecord> _attendanceRecords = new();
    private int _nextTuitionId = 1;
    private int _nextRecoveryId = 1;
    private int _nextOnlineServiceId = 1;
    private int _nextAttendanceId = 1;
    private int _nextOrderNumber = 16609;

    private static readonly IReadOnlyList<OnlineServiceDefinition> ServiceCatalog = new[]
    {
        new OnlineServiceDefinition
        {
            Order = 1,
            Code = "ATTENDANCE_RECOVERY",
            Name = "ĐĂNG KÝ KHÔI PHỤC ĐIỂM DANH",
            Description = "",
            BaseFee = 0m,
            RequiresCourse = true,
            IsAttendanceRecovery = true,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 2,
            Code = "RETAKE_FREE_V2",
            Name = "ĐĂNG KÝ HỌC LẠI MIỄN PHÍ-V2",
            Description = "ĐĂNG KÝ HỌC LẠI MIỄN PHÍ CHO SINH VIÊN",
            BaseFee = 0m,
            RequiresCourse = true,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 3,
            Code = "CHANGE_MAJOR_V3",
            Name = "ĐĂNG KÝ CHUYỂN NGÀNH-V3",
            Description = "",
            BaseFee = 200_000m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 4,
            Code = "REISSUE_CARD",
            Name = "ĐĂNG KÝ CẤP LẠI THẺ",
            Description = "ÁP DỤNG CHO TRƯỜNG HỢP MẤT/ HỎNG THẺ SV. SV MỚI NHẬP HỌC KHÔNG ĐĂNG KÝ DỊCH VỤ NÀY",
            BaseFee = 50_000m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 5,
            Code = "CHANGE_CAMPUS_V2",
            Name = "ĐĂNG KÝ CHUYỂN CƠ SỞ-V2",
            Description = "",
            BaseFee = 200_000m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 6,
            Code = "COURSE_EXEMPTION",
            Name = "ĐĂNG KÝ MIỄN GIẢM HỌC PHẦN",
            Description = "",
            BaseFee = 0m,
            RequiresCourse = true,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 7,
            Code = "UPDATE_INFO",
            Name = "ĐĂNG KÝ THAY ĐỔI THÔNG TIN",
            Description = "",
            BaseFee = 0m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 8,
            Code = "WITHDRAWAL",
            Name = "ĐĂNG KÝ THÔI HỌC",
            Description = "",
            BaseFee = 0m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 9,
            Code = "STUDENT_CONFIRMATION",
            Name = "ĐĂNG KÝ XÁC NHẬN SINH VIÊN",
            Description = "SINH VIÊN DOWNLOAD MẪU XÁC NHẬN, ĐIỀN ĐẦY ĐỦ THÔNG TIN VÀ UPLOAD LÊN ĐĂNG KÝ",
            BaseFee = 20_000m,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 10,
            Code = "RETAKE_COURSE",
            Name = "ĐĂNG KÝ HỌC LẠI",
            Description = "ĐĂNG KÝ HỌC LẠI CHO SINH VIÊN BỊ TRƯỢT MÔN",
            BaseFee = 0m,
            FeePerCredit = true,
            RequiresCourse = true
        },
        new OnlineServiceDefinition
        {
            Order = 11,
            Code = "DEFER_COURSE",
            Name = "ĐĂNG KÝ TẠM HOÃN MÔN HỌC",
            Description = "DỊCH VỤ ÁP DỤNG CHO TRƯỜNG HỢP SV CẦN TẠM HOÃN MÔN HỌC KHI LỚP HỌC CHƯA KẾT THÚC",
            BaseFee = 0m,
            RequiresCourse = true,
            SupportsAttachment = true
        },
        new OnlineServiceDefinition
        {
            Order = 12,
            Code = "OTHER_SERVICE",
            Name = "ĐĂNG KÝ DỊCH VỤ KHÁC",
            Description = "DÙNG CHUNG CHO CÁC DỊCH VỤ KHÔNG MẤT PHÍ NHƯ: THẮC MẮC, KHIẾU NẠI,...",
            BaseFee = 0m,
            SupportsAttachment = true
        }
    };

    private static readonly string[] TuitionHeaders =
    {
        "Id", "StudentId", "CourseId", "Semester", "Amount",
        "Status", "PaymentMethod", "TransactionCode", "PaidAt", "Note", "CreatedAt"
    };

    private static readonly string[] RecoveryHeaders =
    {
        "Id", "StudentId", "CourseId", "SessionDate", "SlotIndex", "Room",
        "ReasonCategory", "ReasonDetail", "EvidenceNote", "Status",
        "ReviewerNote", "ReviewedAt", "CreatedAt"
    };

    private static readonly string[] OnlineServiceHeaders =
    {
        "Id", "OrderCode", "StudentId", "ServiceCode", "ServiceName",
        "CourseId", "SessionDate", "SlotIndex", "Room", "Fee", "IsPaid",
        "Details", "AttachmentName", "Status", "NotificationMessage",
        "CreatedAt", "CompletedAt", "Rating", "RatingComment"
    };

    private static readonly string[] AttendanceHeaders =
    {
        "Id", "CourseId", "StudentId", "SessionDate", "SlotIndex",
        "Status", "Note", "MarkedBy", "MarkedAt", "CreatedAt"
    };

    public StudentPortalService(IWebHostEnvironment env)
    {
        var csvDir = Path.Combine(env.ContentRootPath, "App_Data", "csv");
        Directory.CreateDirectory(csvDir);
        _tuitionPath = Path.Combine(csvDir, "tuition_payments.csv");
        _recoveryPath = Path.Combine(csvDir, "attendance_recoveries.csv");
        _onlineServicePath = Path.Combine(csvDir, "online_services.csv");
        _attendancePath = Path.Combine(csvDir, "attendance_records.csv");

        LoadOrSeedAll();
    }

    public IReadOnlyList<OnlineServiceDefinition> GetOnlineServiceCatalog() => ServiceCatalog;

    public OnlineServiceDefinition? GetServiceDefinition(string serviceCode) =>
        ServiceCatalog.FirstOrDefault(s => s.Code.Equals(serviceCode, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<(DayOfWeek Day, int Slot, string ClassCode, string Room, string Mode)> GetCourseWeeklyBlueprint(Course course)
    {
        return course.CourseCode.ToUpperInvariant() switch
        {
            "SE101" => new[]
            {
                (DayOfWeek.Monday, 1, "SE08201", "D408", "Offline"),
                (DayOfWeek.Monday, 2, "SE08201", "D408", "Offline"),
                (DayOfWeek.Thursday, 1, "SE08201", "Lab B201", "Offline")
            },
            "IS201" => new[]
            {
                (DayOfWeek.Tuesday, 2, "IS08201", "A205", "Offline"),
                (DayOfWeek.Thursday, 2, "IS08201", "Lab C105", "Offline")
            },
            "SE102" => new[]
            {
                (DayOfWeek.Wednesday, 1, "SE08202", "A302", "Offline"),
                (DayOfWeek.Friday, 3, "SE08202", "Lab B204", "Offline")
            },
            _ => new[]
            {
                (DayOfWeek.Saturday, ((Math.Abs(course.Id) % 2) + 1), $"TC08{course.Id:00}", $"D30{(course.Id % 5) + 1}", "Offline"),
                (DayOfWeek.Wednesday, 4, $"TC08{course.Id:00}", $"Lab B20{(course.Id % 5) + 1}", "Offline")
            }
        };
    }

    public string GetSlotTimeLabel(int slotIndex) => slotIndex switch
    {
        1 => "Slot 1 (7:15 - 9:15)",
        2 => "Slot 2 (9:25 - 11:25)",
        3 => "Slot 3 (12:00 - 14:00)",
        4 => "Slot 4 (14:10 - 16:10)",
        5 => "Slot 5 (16:20 - 18:20)",
        6 => "Slot 6 (18:30 - 20:30)",
        _ => $"Slot {slotIndex}"
    };

    public bool IsDefaultAbsentSession(int studentId, Course course, DateTime sessionDate, int slotIndex)
    {
        var today = DateTime.Today;
        if (sessionDate.Date > today) return false;
        if (sessionDate.Date == today && slotIndex > 1) return false;

        var daysAgo = (today - sessionDate.Date).Days;
        if (daysAgo < 0 || daysAgo > 21) return false;

        var code = course.CourseCode.ToUpperInvariant();
        if (code == "SE102" && sessionDate.DayOfWeek == DayOfWeek.Friday && slotIndex == 3 && daysAgo <= 10)
        {
            return true;
        }
        if (code == "IS201" && sessionDate.DayOfWeek == DayOfWeek.Tuesday && slotIndex == 2 && daysAgo <= 10)
        {
            return true;
        }
        if (code == "SE101" && sessionDate.DayOfWeek == DayOfWeek.Thursday && slotIndex == 1 && daysAgo >= 7 && daysAgo <= 14)
        {
            return true;
        }

        if (code != "SE101" && code != "SE102" && code != "IS201" && daysAgo >= 3 && daysAgo <= 9 && slotIndex <= 2)
        {
            return true;
        }

        return false;
    }

    public string ResolveSessionAttendanceState(
        int studentId,
        Course course,
        string enrollmentStatus,
        DateTime sessionDate,
        int slotIndex,
        IReadOnlyList<AttendanceRecoveryRequest> studentRequests)
    {
        if (enrollmentStatus == EnrollmentStatus.Pending)
        {
            return "Pending";
        }

        // 1. Ưu tiên kiểm tra đơn Khôi phục điểm danh mới từ Dịch vụ trực tuyến
        OnlineServiceRequest? matchedOnline;
        AttendanceRecord? teacherRecord;
        lock (_syncLock)
        {
            matchedOnline = _onlineServices
                .Where(r => r.StudentId == studentId
                         && r.ServiceCode == "ATTENDANCE_RECOVERY"
                         && r.CourseId == course.Id
                         && r.SessionDate.HasValue && r.SessionDate.Value.Date == sessionDate.Date
                         && r.SlotIndex == slotIndex
                         && r.Status != OnlineServiceStatus.Cancelled)
                .OrderByDescending(r => r.CreatedAt)
                .FirstOrDefault();

            teacherRecord = _attendanceRecords
                .FirstOrDefault(a => a.StudentId == studentId
                                  && a.CourseId == course.Id
                                  && a.SessionDate.Date == sessionDate.Date
                                  && a.SlotIndex == slotIndex);
        }

        if (matchedOnline != null)
        {
            if (matchedOnline.Status == OnlineServiceStatus.Closed) return "Restored";
            if (matchedOnline.Status == OnlineServiceStatus.Processing
                || matchedOnline.Status == OnlineServiceStatus.InstructorConfirmed)
            {
                return "PendingRecovery";
            }
        }

        // 2. Tương thích với bản ghi khôi phục điểm danh cũ (nếu có)
        var matchedLegacy = studentRequests
            .Where(r => r.StudentId == studentId
                     && r.CourseId == course.Id
                     && r.SessionDate.Date == sessionDate.Date
                     && r.SlotIndex == slotIndex)
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefault();

        if (matchedLegacy != null)
        {
            if (matchedLegacy.Status == AttendanceRecoveryStatus.Approved) return "Restored";
            if (matchedLegacy.Status == AttendanceRecoveryStatus.Pending) return "PendingRecovery";
        }

        // 3. Ưu tiên dữ liệu điểm danh thực tế do Giảng viên đã lưu (đồng bộ trực tiếp lên lịch SV)
        if (teacherRecord != null)
        {
            return teacherRecord.Status switch
            {
                AttendanceRecordStatus.Absent => "Absent",
                AttendanceRecordStatus.Late => "Late",
                AttendanceRecordStatus.Excused => "Excused",
                _ => "Attended"
            };
        }

        var today = DateTime.Today;
        bool isPast = sessionDate.Date < today || (sessionDate.Date == today && slotIndex <= 1);
        if (!isPast)
        {
            return "NotYet";
        }

        if (IsDefaultAbsentSession(studentId, course, sessionDate, slotIndex))
        {
            return "Absent";
        }

        return "Attended";
    }

    // ==================== HỌC PHÍ ====================

    public Task<IReadOnlyList<TuitionPayment>> GetTuitionPaymentsByStudentAsync(int studentId)
    {
        lock (_syncLock)
        {
            var result = _tuitionPayments
                .Where(p => p.StudentId == studentId)
                .OrderByDescending(p => p.PaidAt ?? p.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<TuitionPayment>>(result);
        }
    }

    public Task<IReadOnlyList<TuitionPayment>> GetAllTuitionPaymentsAsync()
    {
        lock (_syncLock)
        {
            var result = _tuitionPayments
                .OrderByDescending(p => p.PaidAt ?? p.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<TuitionPayment>>(result);
        }
    }

    public Task<(bool Success, string Message, TuitionPayment? Payment)> PayCourseTuitionAsync(
        int studentId,
        int courseId,
        decimal amount,
        string paymentMethod,
        string? note = null)
    {
        lock (_syncLock)
        {
            var alreadyPaid = _tuitionPayments.FirstOrDefault(p =>
                p.StudentId == studentId &&
                p.CourseId == courseId &&
                p.Status == TuitionStatus.Paid);

            if (alreadyPaid != null)
            {
                return Task.FromResult<(bool, string, TuitionPayment?)>(
                    (false, "Học phần này đã được thanh toán học phí trước đó.", alreadyPaid));
            }

            var now = DateTime.Now;
            var payment = new TuitionPayment
            {
                Id = _nextTuitionId++,
                StudentId = studentId,
                CourseId = courseId,
                Semester = CurrentSemester,
                Amount = amount,
                Status = TuitionStatus.Paid,
                PaymentMethod = string.IsNullOrWhiteSpace(paymentMethod) ? "Chuyển khoản QR" : paymentMethod.Trim(),
                TransactionCode = $"TCM-HP-{now:yyyyMMdd}-{_nextTuitionId:000}",
                PaidAt = now,
                Note = string.IsNullOrWhiteSpace(note) ? "Thanh toán học phí trực tuyến qua Cổng Sinh viên" : note.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _tuitionPayments.Add(payment);
            SaveTuitionPayments();
            return Task.FromResult<(bool, string, TuitionPayment?)>(
                (true, $"Thanh toán học phí thành công! Mã biên lai: {payment.TransactionCode}.", payment));
        }
    }

    public Task<(bool Success, string Message, int PaidCoursesCount)> PayAllRemainingTuitionAsync(
        int studentId,
        IEnumerable<(int CourseId, decimal Amount)> unpaidCourses,
        string paymentMethod)
    {
        lock (_syncLock)
        {
            var list = unpaidCourses.ToList();
            if (list.Count == 0)
            {
                return Task.FromResult((false, "Bạn không còn khoản công nợ học phí nào cần thanh toán.", 0));
            }

            var now = DateTime.Now;
            int paidCount = 0;
            var method = string.IsNullOrWhiteSpace(paymentMethod) ? "Chuyển khoản QR" : paymentMethod.Trim();
            var batchCode = $"TCM-HP-{now:yyyyMMdd}-{_nextTuitionId:000}";

            foreach (var item in list)
            {
                bool exists = _tuitionPayments.Any(p =>
                    p.StudentId == studentId &&
                    p.CourseId == item.CourseId &&
                    p.Status == TuitionStatus.Paid);
                if (exists) continue;

                _tuitionPayments.Add(new TuitionPayment
                {
                    Id = _nextTuitionId++,
                    StudentId = studentId,
                    CourseId = item.CourseId,
                    Semester = CurrentSemester,
                    Amount = item.Amount,
                    Status = TuitionStatus.Paid,
                    PaymentMethod = method,
                    TransactionCode = batchCode,
                    PaidAt = now,
                    Note = "Thanh toán toàn bộ công nợ học kỳ",
                    CreatedAt = DateTime.UtcNow
                });
                paidCount++;
            }

            if (paidCount == 0)
            {
                return Task.FromResult((false, "Tất cả học phần đã được thanh toán.", 0));
            }

            SaveTuitionPayments();
            return Task.FromResult((true, $"Đã thanh toán thành công {paidCount} học phần! Mã giao dịch: {batchCode}.", paidCount));
        }
    }

    // ==================== KHÔI PHỤC ĐIỂM DANH (LEGACY COMPAT) ====================

    public Task<IReadOnlyList<AttendanceRecoveryRequest>> GetRecoveryRequestsByStudentAsync(int studentId)
    {
        lock (_syncLock)
        {
            var result = _recoveryRequests
                .Where(r => r.StudentId == studentId)
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<AttendanceRecoveryRequest>>(result);
        }
    }

    public Task<IReadOnlyList<AttendanceRecoveryRequest>> GetAllRecoveryRequestsAsync()
    {
        lock (_syncLock)
        {
            var result = _recoveryRequests
                .OrderByDescending(r => r.Status == AttendanceRecoveryStatus.Pending)
                .ThenByDescending(r => r.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<AttendanceRecoveryRequest>>(result);
        }
    }

    public Task<int> GetPendingRecoveryCountAsync()
    {
        lock (_syncLock)
        {
            return Task.FromResult(_recoveryRequests.Count(r => r.Status == AttendanceRecoveryStatus.Pending));
        }
    }

    public Task<(bool Success, string Message)> CreateRecoveryRequestAsync(AttendanceRecoveryRequest request)
    {
        lock (_syncLock)
        {
            if (request.SessionDate.Date > DateTime.Today)
            {
                return Task.FromResult((false, "Không thể gửi yêu cầu khôi phục điểm danh cho buổi học chưa diễn ra."));
            }

            bool duplicate = _recoveryRequests.Any(r =>
                r.StudentId == request.StudentId &&
                r.CourseId == request.CourseId &&
                r.SessionDate.Date == request.SessionDate.Date &&
                r.SlotIndex == request.SlotIndex &&
                (r.Status == AttendanceRecoveryStatus.Pending || r.Status == AttendanceRecoveryStatus.Approved));

            if (duplicate)
            {
                return Task.FromResult((false, "Buổi học này đã có đơn khôi phục đang chờ duyệt hoặc đã được khôi phục."));
            }

            request.Id = _nextRecoveryId++;
            request.Status = AttendanceRecoveryStatus.Pending;
            request.CreatedAt = DateTime.UtcNow;
            _recoveryRequests.Add(request);
            SaveRecoveryRequests();
            return Task.FromResult((true, "Đã gửi đơn xin khôi phục điểm danh thành công!"));
        }
    }

    public Task<(bool Success, string Message)> CancelRecoveryRequestAsync(int requestId, int studentId)
    {
        lock (_syncLock)
        {
            var existing = _recoveryRequests.FirstOrDefault(r => r.Id == requestId && r.StudentId == studentId);
            if (existing == null) return Task.FromResult((false, "Không tìm thấy đơn khôi phục điểm danh."));
            if (existing.Status != AttendanceRecoveryStatus.Pending) return Task.FromResult((false, "Chỉ có thể hủy đơn đang chờ duyệt."));

            _recoveryRequests.Remove(existing);
            SaveRecoveryRequests();
            return Task.FromResult((true, "Đã hủy yêu cầu khôi phục điểm danh."));
        }
    }

    public Task<(bool Success, string Message)> ReviewRecoveryRequestAsync(int requestId, bool approve, string? reviewerNote)
    {
        lock (_syncLock)
        {
            var existing = _recoveryRequests.FirstOrDefault(r => r.Id == requestId);
            if (existing == null) return Task.FromResult((false, "Không tìm thấy đơn khôi phục điểm danh."));

            existing.Status = approve ? AttendanceRecoveryStatus.Approved : AttendanceRecoveryStatus.Rejected;
            existing.ReviewerNote = string.IsNullOrWhiteSpace(reviewerNote)
                ? (approve ? "Đã xác nhận có mặt. Đã khôi phục điểm danh." : "Minh chứng chưa đầy đủ.")
                : reviewerNote.Trim();
            existing.ReviewedAt = DateTime.Now;
            SaveRecoveryRequests();
            return Task.FromResult((true, approve ? "Đã duyệt khôi phục điểm danh!" : "Đã từ chối yêu cầu."));
        }
    }

    // ==================== DỊCH VỤ TRỰC TUYẾN ====================

    public Task<IReadOnlyList<OnlineServiceRequest>> GetOnlineServicesByStudentAsync(int studentId)
    {
        lock (_syncLock)
        {
            var result = _onlineServices
                .Where(r => r.StudentId == studentId)
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .ToList();
            return Task.FromResult<IReadOnlyList<OnlineServiceRequest>>(result);
        }
    }

    public Task<IReadOnlyList<OnlineServiceRequest>> GetAllOnlineServicesAsync()
    {
        lock (_syncLock)
        {
            var result = _onlineServices
                .OrderByDescending(r => r.Status == OnlineServiceStatus.InstructorConfirmed)
                .ThenByDescending(r => r.Status == OnlineServiceStatus.Processing)
                .ThenByDescending(r => r.Status == OnlineServiceStatus.WaitingPayment)
                .ThenByDescending(r => r.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<OnlineServiceRequest>>(result);
        }
    }

    public Task<int> GetPendingOnlineServiceCountAsync()
    {
        lock (_syncLock)
        {
            return Task.FromResult(_onlineServices.Count(r =>
                r.Status == OnlineServiceStatus.Processing ||
                r.Status == OnlineServiceStatus.InstructorConfirmed));
        }
    }

    public Task<int> GetPendingOtherOnlineServiceCountAsync()
    {
        lock (_syncLock)
        {
            return Task.FromResult(_onlineServices.Count(r =>
                !r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase) &&
                r.Status == OnlineServiceStatus.Processing));
        }
    }

    public Task<int> GetPendingAttendanceRecoveryCountForAdminAsync()
    {
        lock (_syncLock)
        {
            return Task.FromResult(_onlineServices.Count(r =>
                r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase) &&
                (r.Status == OnlineServiceStatus.InstructorConfirmed || r.Status == OnlineServiceStatus.Processing)));
        }
    }

    public Task<int> GetPendingAttendanceRecoveryCountForCoursesAsync(IEnumerable<int> courseIds)
    {
        var set = courseIds.ToHashSet();
        lock (_syncLock)
        {
            return Task.FromResult(_onlineServices.Count(r =>
                r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase) &&
                r.Status == OnlineServiceStatus.Processing &&
                r.CourseId.HasValue && set.Contains(r.CourseId.Value)));
        }
    }

    public Task<(bool Success, string Message, OnlineServiceRequest? Created)> CreateOnlineServiceRequestAsync(OnlineServiceRequest request)
    {
        lock (_syncLock)
        {
            var def = GetServiceDefinition(request.ServiceCode);
            if (def == null)
            {
                return Task.FromResult<(bool, string, OnlineServiceRequest?)>((false, "Loại dịch vụ trực tuyến không hợp lệ.", null));
            }

            if (def.IsAttendanceRecovery)
            {
                if (!request.CourseId.HasValue || !request.SessionDate.HasValue || !request.SlotIndex.HasValue)
                {
                    return Task.FromResult<(bool, string, OnlineServiceRequest?)>((false, "Vui lòng chọn đầy đủ Học phần, Ngày học và Ca học cần khôi phục điểm danh.", null));
                }

                if (request.SessionDate.Value.Date > DateTime.Today)
                {
                    return Task.FromResult<(bool, string, OnlineServiceRequest?)>((false, "Không thể đăng ký khôi phục điểm danh cho buổi học chưa diễn ra.", null));
                }

                bool dup = _onlineServices.Any(r =>
                    r.StudentId == request.StudentId &&
                    r.ServiceCode == "ATTENDANCE_RECOVERY" &&
                    r.CourseId == request.CourseId &&
                    r.SessionDate.HasValue && r.SessionDate.Value.Date == request.SessionDate.Value.Date &&
                    r.SlotIndex == request.SlotIndex &&
                    (r.Status == OnlineServiceStatus.Processing
                        || r.Status == OnlineServiceStatus.InstructorConfirmed
                        || r.Status == OnlineServiceStatus.Closed));

                if (dup)
                {
                    return Task.FromResult<(bool, string, OnlineServiceRequest?)>((false, "Buổi học này đã có đơn khôi phục điểm danh đang xử lý hoặc đã được đồng ý.", null));
                }
            }

            request.Id = _nextOnlineServiceId++;
            request.OrderCode = $"#{_nextOrderNumber++}";
            request.ServiceName = def.Name;
            request.CreatedAt = DateTime.Now;
            request.CompletedAt = null;
            request.Rating = null;
            request.RatingComment = null;

            if (request.Fee > 0m)
            {
                request.IsPaid = false;
                request.Status = OnlineServiceStatus.WaitingPayment;
                request.NotificationMessage = $"CHỜ THANH TOÁN LỆ PHÍ ({request.Fee:N0} đ) TẠI MỤC HỌC PHÍ (DEBTLIST)";
            }
            else if (def.IsAttendanceRecovery)
            {
                request.IsPaid = true;
                request.Status = OnlineServiceStatus.Processing;
                request.NotificationMessage = "ĐÃ TIẾP NHẬN - ĐANG CHỜ GIẢNG VIÊN BỘ MÔN XÁC NHẬN";
            }
            else
            {
                request.IsPaid = true;
                request.Status = OnlineServiceStatus.Processing;
                request.NotificationMessage = "ĐÃ TIẾP NHẬN YÊU CẦU - ĐANG CHỜ PHÒNG ĐÀO TẠO XỬ LÝ";
            }

            _onlineServices.Add(request);
            SaveOnlineServices();

            var msg = request.Fee > 0m
                ? $"Đăng ký dịch vụ {def.Name} thành công (Mã đơn {request.OrderCode}). Vui lòng thanh toán lệ phí {request.Fee:N0} đ để chuyển sang xử lý."
                : $"Đăng ký dịch vụ {def.Name} thành công! Mã đơn của bạn là {request.OrderCode}.";

            return Task.FromResult<(bool, string, OnlineServiceRequest?)>((true, msg, request));
        }
    }

    public Task<(bool Success, string Message)> PayOnlineServiceFeeAsync(int requestId, int studentId, string paymentMethod = "Chuyển khoản QR (VietQR)")
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r => r.Id == requestId && (studentId == 0 || r.StudentId == studentId));
            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn dịch vụ cần thanh toán."));
            }

            if (req.Status != OnlineServiceStatus.WaitingPayment)
            {
                return Task.FromResult((false, "Đơn dịch vụ này không ở trạng thái Chờ thanh toán."));
            }

            var now = DateTime.Now;
            req.IsPaid = true;
            req.Status = OnlineServiceStatus.Processing;
            req.NotificationMessage = $"ĐÃ THANH TOÁN LỆ PHÍ ({req.Fee:N0} đ) - ĐANG CHỜ PHÒNG ĐÀO TẠO XỬ LÝ";
            SaveOnlineServices();

            // Ghi nhận biên lai vào lịch sử giao dịch học phí / tài chính sinh viên
            var txCode = $"TCM-DV-{now:yyyyMMdd}-{_nextTuitionId:000}";
            _tuitionPayments.Add(new TuitionPayment
            {
                Id = _nextTuitionId++,
                StudentId = req.StudentId,
                CourseId = req.CourseId ?? 0,
                Semester = CurrentSemester,
                Amount = req.Fee,
                Status = TuitionStatus.Paid,
                PaymentMethod = paymentMethod,
                TransactionCode = txCode,
                PaidAt = now,
                Note = $"Thanh toán lệ phí dịch vụ {req.OrderCode}: {req.ServiceName}",
                CreatedAt = DateTime.UtcNow
            });
            SaveTuitionPayments();

            return Task.FromResult((true, $"Thanh toán lệ phí đơn {req.OrderCode} thành công (Mã biên lai: {txCode}). Đơn đã được chuyển sang Đang xử lý!"));
        }
    }

    public Task<(bool Success, string Message)> CancelOnlineServiceRequestAsync(int requestId, int studentId)
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r => r.Id == requestId && r.StudentId == studentId);
            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn dịch vụ."));
            }

            if (req.Status != OnlineServiceStatus.Processing
                && req.Status != OnlineServiceStatus.WaitingPayment
                && req.Status != OnlineServiceStatus.InstructorConfirmed)
            {
                return Task.FromResult((false, "Chỉ có thể hủy đơn đang ở trạng thái Chờ thanh toán hoặc Đang xử lý."));
            }

            req.Status = OnlineServiceStatus.Cancelled;
            req.CompletedAt = DateTime.Now;
            req.NotificationMessage = "SINH VIÊN ĐÃ TỰ HỦY YÊU CẦU";
            SaveOnlineServices();

            return Task.FromResult((true, $"Đã hủy đơn dịch vụ {req.OrderCode}."));
        }
    }

    public Task<(bool Success, string Message)> RateOnlineServiceRequestAsync(int requestId, int studentId, int rating, string? comment)
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r => r.Id == requestId && r.StudentId == studentId);
            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn dịch vụ cần đánh giá."));
            }

            if (req.Status != OnlineServiceStatus.Closed && req.Status != OnlineServiceStatus.Rejected)
            {
                return Task.FromResult((false, "Chỉ có thể đánh giá các đơn dịch vụ đã hoàn thành."));
            }

            req.Rating = Math.Clamp(rating, 1, 5);
            req.RatingComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
            SaveOnlineServices();

            return Task.FromResult((true, $"Cảm ơn bạn đã đánh giá {req.Rating}/5 sao cho đơn {req.OrderCode}!"));
        }
    }

    public Task<(bool Success, string Message)> ReviewOnlineServiceRequestAsync(int requestId, bool approve, string? notificationMessage)
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r => r.Id == requestId);
            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn dịch vụ trực tuyến."));
            }

            req.CompletedAt = DateTime.Now;
            if (approve)
            {
                req.Status = OnlineServiceStatus.Closed;
                req.NotificationMessage = string.IsNullOrWhiteSpace(notificationMessage)
                    ? "ĐÃ ĐỒNG Ý YÊU CẦU()"
                    : $"ĐÃ ĐỒNG Ý YÊU CẦU({notificationMessage.Trim()})";
            }
            else
            {
                req.Status = OnlineServiceStatus.Rejected;
                req.NotificationMessage = string.IsNullOrWhiteSpace(notificationMessage)
                    ? "ĐÃ TỪ CHỐI YÊU CẦU (KHÔNG ĐỦ ĐIỀU KIỆN / MINH CHỨNG)"
                    : $"ĐÃ TỪ CHỐI YÊU CẦU ({notificationMessage.Trim()})";
            }

            SaveOnlineServices();
            return Task.FromResult((true, approve
                ? $"Đã duyệt hoàn thành đơn {req.OrderCode} ({req.ServiceName})!"
                : $"Đã từ chối đơn {req.OrderCode}."));
        }
    }

    public Task<(bool Success, string Message)> InstructorConfirmAttendanceRecoveryAsync(
        int requestId,
        string instructorDisplayName,
        bool confirm,
        string? note)
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r =>
                r.Id == requestId &&
                r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase));

            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn khôi phục điểm danh."));
            }

            if (req.Status != OnlineServiceStatus.Processing)
            {
                return Task.FromResult((false, "Đơn này đã được xác nhận hoặc đã hoàn tất trước đó."));
            }

            var gvLabel = string.IsNullOrWhiteSpace(instructorDisplayName) ? "Giảng viên" : instructorDisplayName.Trim();
            var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

            if (confirm)
            {
                req.Status = OnlineServiceStatus.InstructorConfirmed;
                req.NotificationMessage = trimmedNote == null
                    ? $"GV {gvLabel} ĐÃ XÁC NHẬN CÓ MẶT — CHỜ PHÒNG ĐÀO TẠO PHÊ DUYỆT"
                    : $"GV {gvLabel} ĐÃ XÁC NHẬN CÓ MẶT ({trimmedNote}) — CHỜ PHÒNG ĐÀO TẠO PHÊ DUYỆT";
                SaveOnlineServices();
                return Task.FromResult((true, $"Đã xác nhận đơn {req.OrderCode} và chuyển lên Phòng Đào tạo (Admin) phê duyệt!"));
            }
            else
            {
                req.Status = OnlineServiceStatus.Rejected;
                req.CompletedAt = DateTime.Now;
                req.NotificationMessage = trimmedNote == null
                    ? $"GV {gvLabel} TỪ CHỐI XÁC NHẬN (SINH VIÊN KHÔNG CÓ MẶT TRONG BUỔI HỌC)"
                    : $"GV {gvLabel} TỪ CHỐI XÁC NHẬN ({trimmedNote})";
                SaveOnlineServices();
                return Task.FromResult((true, $"Đã từ chối xác nhận đơn khôi phục điểm danh {req.OrderCode}."));
            }
        }
    }

    public Task<(bool Success, string Message)> AdminReviewAttendanceRecoveryAsync(
        int requestId,
        bool approve,
        string? note)
    {
        lock (_syncLock)
        {
            var req = _onlineServices.FirstOrDefault(r =>
                r.Id == requestId &&
                r.ServiceCode.Equals("ATTENDANCE_RECOVERY", StringComparison.OrdinalIgnoreCase));

            if (req == null)
            {
                return Task.FromResult((false, "Không tìm thấy đơn khôi phục điểm danh."));
            }

            if (req.Status != OnlineServiceStatus.InstructorConfirmed && req.Status != OnlineServiceStatus.Processing)
            {
                return Task.FromResult((false, "Đơn khôi phục điểm danh này đã được xử lý xong."));
            }

            bool wasConfirmedByInstructor = req.Status == OnlineServiceStatus.InstructorConfirmed;
            var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            req.CompletedAt = DateTime.Now;

            if (approve)
            {
                req.Status = OnlineServiceStatus.Closed;
                var prefix = wasConfirmedByInstructor
                    ? "ĐÃ ĐỒNG Ý KHÔI PHỤC ĐIỂM DANH (GV ĐÃ XÁC NHẬN)"
                    : "ĐÃ ĐỒNG Ý KHÔI PHỤC ĐIỂM DANH (PHÒNG ĐÀO TẠO DUYỆT TRỰC TIẾP)";
                req.NotificationMessage = trimmedNote == null ? prefix : $"{prefix} - {trimmedNote}";
                SaveOnlineServices();
                return Task.FromResult((true, $"Phòng Đào tạo đã duyệt khôi phục điểm danh đơn {req.OrderCode}! Lịch học sinh viên đã được cập nhật."));
            }
            else
            {
                req.Status = OnlineServiceStatus.Rejected;
                req.NotificationMessage = trimmedNote == null
                    ? "PHÒNG ĐÀO TẠO TỪ CHỐI KHÔI PHỤC ĐIỂM DANH (KHÔNG ĐỦ ĐIỀU KIỆN)"
                    : $"PHÒNG ĐÀO TẠO TỪ CHỐI KHÔI PHỤC ({trimmedNote})";
                SaveOnlineServices();
                return Task.FromResult((true, $"Phòng Đào tạo đã từ chối đơn khôi phục điểm danh {req.OrderCode}."));
            }
        }
    }

    // ==================== ĐIỂM DANH LỚP HỌC (GIẢNG VIÊN / ADMIN) ====================

    public Task<IReadOnlyList<AttendanceRecord>> GetAttendanceByCourseAsync(int courseId)
    {
        lock (_syncLock)
        {
            var result = _attendanceRecords
                .Where(a => a.CourseId == courseId)
                .OrderByDescending(a => a.SessionDate)
                .ThenBy(a => a.SlotIndex)
                .ThenBy(a => a.StudentId)
                .Select(CloneAttendance)
                .ToList();
            return Task.FromResult<IReadOnlyList<AttendanceRecord>>(result);
        }
    }

    public Task<IReadOnlyList<AttendanceRecord>> GetAttendanceBySessionAsync(int courseId, DateTime sessionDate, int slotIndex)
    {
        var date = sessionDate.Date;
        lock (_syncLock)
        {
            var result = _attendanceRecords
                .Where(a => a.CourseId == courseId && a.SessionDate.Date == date && a.SlotIndex == slotIndex)
                .OrderBy(a => a.StudentId)
                .Select(CloneAttendance)
                .ToList();
            return Task.FromResult<IReadOnlyList<AttendanceRecord>>(result);
        }
    }

    public Task<IReadOnlyList<AttendanceRecord>> GetAttendanceByStudentAsync(int studentId)
    {
        lock (_syncLock)
        {
            var result = _attendanceRecords
                .Where(a => a.StudentId == studentId)
                .OrderByDescending(a => a.SessionDate)
                .ThenBy(a => a.SlotIndex)
                .Select(CloneAttendance)
                .ToList();
            return Task.FromResult<IReadOnlyList<AttendanceRecord>>(result);
        }
    }

    public Task<(bool Success, string Message, int PresentCount, int AbsentCount, int LateCount, int ExcusedCount)> SaveSessionAttendanceAsync(
        int courseId,
        DateTime sessionDate,
        int slotIndex,
        string markedBy,
        IReadOnlyList<(int StudentId, string Status, string? Note)> entries)
    {
        if (entries == null || entries.Count == 0)
        {
            return Task.FromResult((false, "Lớp chưa có sinh viên nào được duyệt để điểm danh.", 0, 0, 0, 0));
        }

        var date = sessionDate.Date;
        var slot = Math.Clamp(slotIndex, 1, 6);
        var actor = string.IsNullOrWhiteSpace(markedBy) ? "Giảng viên" : markedBy.Trim();
        var now = DateTime.Now;

        int present = 0, absent = 0, late = 0, excused = 0;

        lock (_syncLock)
        {
            foreach (var (studentId, rawStatus, rawNote) in entries)
            {
                var status = AttendanceRecordStatus.Normalize(rawStatus);
                var note = string.IsNullOrWhiteSpace(rawNote) ? null : rawNote.Trim();

                switch (status)
                {
                    case AttendanceRecordStatus.Present: present++; break;
                    case AttendanceRecordStatus.Absent: absent++; break;
                    case AttendanceRecordStatus.Late: late++; break;
                    case AttendanceRecordStatus.Excused: excused++; break;
                }

                var existing = _attendanceRecords.FirstOrDefault(a =>
                    a.CourseId == courseId &&
                    a.StudentId == studentId &&
                    a.SessionDate.Date == date &&
                    a.SlotIndex == slot);

                if (existing != null)
                {
                    existing.Status = status;
                    existing.Note = note;
                    existing.MarkedBy = actor;
                    existing.MarkedAt = now;
                }
                else
                {
                    _attendanceRecords.Add(new AttendanceRecord
                    {
                        Id = _nextAttendanceId++,
                        CourseId = courseId,
                        StudentId = studentId,
                        SessionDate = date,
                        SlotIndex = slot,
                        Status = status,
                        Note = note,
                        MarkedBy = actor,
                        MarkedAt = now,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            SaveAttendanceRecords();
        }

        var summary = $"Đã lưu điểm danh ngày {date:dd/MM/yyyy} (Slot {slot}): {present} Có mặt, {absent} Vắng, {late} Đi muộn, {excused} Có phép!";
        return Task.FromResult((true, summary, present, absent, late, excused));
    }

    private static AttendanceRecord CloneAttendance(AttendanceRecord a) => new()
    {
        Id = a.Id,
        CourseId = a.CourseId,
        StudentId = a.StudentId,
        SessionDate = a.SessionDate,
        SlotIndex = a.SlotIndex,
        Status = a.Status,
        Note = a.Note,
        MarkedBy = a.MarkedBy,
        MarkedAt = a.MarkedAt,
        CreatedAt = a.CreatedAt
    };

    // ==================== CSV LOAD / SAVE / SEED ====================

    private void LoadOrSeedAll()
    {
        lock (_syncLock)
        {
            if (File.Exists(_tuitionPath))
            {
                LoadTuitionPayments();
            }
            else
            {
                SeedDefaultTuitionPayments();
                SaveTuitionPayments();
            }

            if (File.Exists(_recoveryPath))
            {
                LoadRecoveryRequests();
            }
            else
            {
                SaveRecoveryRequests();
            }

            if (File.Exists(_onlineServicePath))
            {
                LoadOnlineServices();
            }
            else
            {
                SeedDefaultOnlineServices();
                SaveOnlineServices();
            }

            if (File.Exists(_attendancePath))
            {
                LoadAttendanceRecords();
            }
            else
            {
                SaveAttendanceRecords();
            }

            _nextTuitionId = _tuitionPayments.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
            _nextRecoveryId = _recoveryRequests.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
            _nextOnlineServiceId = _onlineServices.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
            _nextAttendanceId = _attendanceRecords.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;

            int maxOrderNum = 16608;
            foreach (var o in _onlineServices)
            {
                if (!string.IsNullOrWhiteSpace(o.OrderCode) &&
                    int.TryParse(o.OrderCode.TrimStart('#'), out var parsed) &&
                    parsed > maxOrderNum)
                {
                    maxOrderNum = parsed;
                }
            }
            _nextOrderNumber = maxOrderNum + 1;
        }
    }

    private void SeedDefaultTuitionPayments()
    {
        _tuitionPayments.Add(new TuitionPayment
        {
            Id = 1,
            StudentId = 7,
            CourseId = 4, // SE101 (4 TC)
            Semester = CurrentSemester,
            Amount = 4 * DefaultFeePerCredit,
            Status = TuitionStatus.Paid,
            PaymentMethod = "Chuyển khoản QR",
            TransactionCode = "TCM-HP-20261116-001",
            PaidAt = new DateTime(2026, 11, 16, 9, 30, 0),
            Note = "Đã đối soát tự động qua cổng thanh toán TCM.EDU",
            CreatedAt = DateTime.UtcNow.AddDays(-9)
        });
    }

    private void SeedDefaultOnlineServices()
    {
        var restoredSessionDate = DateTime.Today.AddDays(-7);
        while (restoredSessionDate.DayOfWeek != DayOfWeek.Thursday)
        {
            restoredSessionDate = restoredSessionDate.AddDays(-1);
        }

        _onlineServices.AddRange(new[]
        {
            new OnlineServiceRequest
            {
                Id = 1,
                OrderCode = "#16608",
                StudentId = 7,
                ServiceCode = "ATTENDANCE_RECOVERY",
                ServiceName = "ĐĂNG KÝ KHÔI PHỤC ĐIỂM DANH",
                CourseId = 4, // SE101
                SessionDate = restoredSessionDate,
                SlotIndex = 1,
                Room = "Lab B201",
                Fee = 0m,
                IsPaid = true,
                Details = "Em có mặt đầy đủ tại phòng Lab B201 và đã nộp bài thực hành SOLID nhưng hệ thống ghi nhận thiếu điểm danh.",
                AttachmentName = "MinhChung_Lab03_SE101.png",
                Status = OnlineServiceStatus.Closed,
                NotificationMessage = "ĐÃ ĐỒNG Ý YÊU CẦU()",
                CreatedAt = new DateTime(2026, 10, 29, 10, 16, 22),
                CompletedAt = new DateTime(2026, 11, 3, 12, 18, 36)
            },
            new OnlineServiceRequest
            {
                Id = 2,
                OrderCode = "#14836",
                StudentId = 7,
                ServiceCode = "ATTENDANCE_RECOVERY",
                ServiceName = "ĐĂNG KÝ KHÔI PHỤC ĐIỂM DANH",
                CourseId = 5, // SE102
                SessionDate = new DateTime(2026, 7, 13),
                SlotIndex = 1,
                Room = "A302",
                Fee = 0m,
                IsPaid = true,
                Details = "Khôi phục điểm danh buổi thực hành ASP.NET Core MVC do lỗi đồng bộ thiết bị điểm danh.",
                Status = OnlineServiceStatus.Closed,
                NotificationMessage = "ĐÃ ĐỒNG Ý YÊU CẦU()",
                CreatedAt = new DateTime(2026, 7, 14, 12, 26, 35),
                CompletedAt = new DateTime(2026, 7, 14, 12, 31, 32)
            },
            new OnlineServiceRequest
            {
                Id = 3,
                OrderCode = "#14053",
                StudentId = 7,
                ServiceCode = "ATTENDANCE_RECOVERY",
                ServiceName = "ĐĂNG KÝ KHÔI PHỤC ĐIỂM DANH",
                CourseId = 6, // IS201
                SessionDate = new DateTime(2026, 5, 3),
                SlotIndex = 2,
                Room = "A205",
                Fee = 0m,
                IsPaid = true,
                Details = "Xin khôi phục điểm danh buổi học PostgreSQL do tham gia đội tuyển Olympic Tin học cấp trường.",
                Status = OnlineServiceStatus.Closed,
                NotificationMessage = "ĐÃ ĐỒNG Ý YÊU CẦU()",
                CreatedAt = new DateTime(2026, 5, 4, 8, 23, 55),
                CompletedAt = new DateTime(2026, 5, 4, 9, 15, 55)
            }
        });
    }

    private void LoadTuitionPayments()
    {
        _tuitionPayments.Clear();
        foreach (var r in CsvHelper.ReadAllRows(_tuitionPath))
        {
            if (r.Length < 11) continue;
            _tuitionPayments.Add(new TuitionPayment
            {
                Id = int.Parse(r[0]),
                StudentId = int.Parse(r[1]),
                CourseId = int.Parse(r[2]),
                Semester = r[3],
                Amount = decimal.Parse(r[4], CultureInfo.InvariantCulture),
                Status = r[5],
                PaymentMethod = r[6],
                TransactionCode = r[7],
                PaidAt = string.IsNullOrEmpty(r[8]) ? null : DateTime.Parse(r[8], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Note = string.IsNullOrEmpty(r[9]) ? null : r[9],
                CreatedAt = DateTime.Parse(r[10], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void SaveTuitionPayments()
    {
        var rows = _tuitionPayments.Select(p => new[]
        {
            p.Id.ToString(),
            p.StudentId.ToString(),
            p.CourseId.ToString(),
            p.Semester,
            p.Amount.ToString(CultureInfo.InvariantCulture),
            p.Status,
            p.PaymentMethod,
            p.TransactionCode,
            p.PaidAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            p.Note ?? string.Empty,
            p.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
        });
        CsvHelper.WriteAllRows(_tuitionPath, TuitionHeaders, rows);
    }

    private void LoadRecoveryRequests()
    {
        _recoveryRequests.Clear();
        foreach (var r in CsvHelper.ReadAllRows(_recoveryPath))
        {
            if (r.Length < 13) continue;
            _recoveryRequests.Add(new AttendanceRecoveryRequest
            {
                Id = int.Parse(r[0]),
                StudentId = int.Parse(r[1]),
                CourseId = int.Parse(r[2]),
                SessionDate = DateTime.Parse(r[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                SlotIndex = int.Parse(r[4]),
                Room = r[5],
                ReasonCategory = r[6],
                ReasonDetail = r[7],
                EvidenceNote = string.IsNullOrEmpty(r[8]) ? null : r[8],
                Status = r[9],
                ReviewerNote = string.IsNullOrEmpty(r[10]) ? null : r[10],
                ReviewedAt = string.IsNullOrEmpty(r[11]) ? null : DateTime.Parse(r[11], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                CreatedAt = DateTime.Parse(r[12], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void SaveRecoveryRequests()
    {
        var rows = _recoveryRequests.Select(x => new[]
        {
            x.Id.ToString(),
            x.StudentId.ToString(),
            x.CourseId.ToString(),
            x.SessionDate.ToString("O", CultureInfo.InvariantCulture),
            x.SlotIndex.ToString(),
            x.Room,
            x.ReasonCategory,
            x.ReasonDetail,
            x.EvidenceNote ?? string.Empty,
            x.Status,
            x.ReviewerNote ?? string.Empty,
            x.ReviewedAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            x.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
        });
        CsvHelper.WriteAllRows(_recoveryPath, RecoveryHeaders, rows);
    }

    private void LoadOnlineServices()
    {
        _onlineServices.Clear();
        foreach (var r in CsvHelper.ReadAllRows(_onlineServicePath))
        {
            if (r.Length < 19) continue;
            _onlineServices.Add(new OnlineServiceRequest
            {
                Id = int.Parse(r[0]),
                OrderCode = r[1],
                StudentId = int.Parse(r[2]),
                ServiceCode = r[3],
                ServiceName = r[4],
                CourseId = string.IsNullOrEmpty(r[5]) ? null : int.Parse(r[5]),
                SessionDate = string.IsNullOrEmpty(r[6]) ? null : DateTime.Parse(r[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                SlotIndex = string.IsNullOrEmpty(r[7]) ? null : int.Parse(r[7]),
                Room = string.IsNullOrEmpty(r[8]) ? null : r[8],
                Fee = decimal.Parse(r[9], CultureInfo.InvariantCulture),
                IsPaid = bool.Parse(r[10]),
                Details = r[11],
                AttachmentName = string.IsNullOrEmpty(r[12]) ? null : r[12],
                Status = r[13],
                NotificationMessage = r[14],
                CreatedAt = DateTime.Parse(r[15], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                CompletedAt = string.IsNullOrEmpty(r[16]) ? null : DateTime.Parse(r[16], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Rating = string.IsNullOrEmpty(r[17]) ? null : int.Parse(r[17]),
                RatingComment = string.IsNullOrEmpty(r[18]) ? null : r[18]
            });
        }
    }

    private void SaveOnlineServices()
    {
        var rows = _onlineServices.Select(x => new[]
        {
            x.Id.ToString(),
            x.OrderCode,
            x.StudentId.ToString(),
            x.ServiceCode,
            x.ServiceName,
            x.CourseId?.ToString() ?? string.Empty,
            x.SessionDate?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            x.SlotIndex?.ToString() ?? string.Empty,
            x.Room ?? string.Empty,
            x.Fee.ToString(CultureInfo.InvariantCulture),
            x.IsPaid.ToString(),
            x.Details,
            x.AttachmentName ?? string.Empty,
            x.Status,
            x.NotificationMessage,
            x.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
            x.CompletedAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            x.Rating?.ToString() ?? string.Empty,
            x.RatingComment ?? string.Empty
        });
        CsvHelper.WriteAllRows(_onlineServicePath, OnlineServiceHeaders, rows);
    }

    private void LoadAttendanceRecords()
    {
        _attendanceRecords.Clear();
        foreach (var r in CsvHelper.ReadAllRows(_attendancePath))
        {
            if (r.Length < 10) continue;
            _attendanceRecords.Add(new AttendanceRecord
            {
                Id = int.Parse(r[0]),
                CourseId = int.Parse(r[1]),
                StudentId = int.Parse(r[2]),
                SessionDate = DateTime.Parse(r[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).Date,
                SlotIndex = int.Parse(r[4]),
                Status = AttendanceRecordStatus.Normalize(r[5]),
                Note = string.IsNullOrEmpty(r[6]) ? null : r[6],
                MarkedBy = r[7],
                MarkedAt = DateTime.Parse(r[8], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                CreatedAt = DateTime.Parse(r[9], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void SaveAttendanceRecords()
    {
        var rows = _attendanceRecords.Select(x => new[]
        {
            x.Id.ToString(),
            x.CourseId.ToString(),
            x.StudentId.ToString(),
            x.SessionDate.Date.ToString("O", CultureInfo.InvariantCulture),
            x.SlotIndex.ToString(),
            x.Status,
            x.Note ?? string.Empty,
            x.MarkedBy,
            x.MarkedAt.ToString("O", CultureInfo.InvariantCulture),
            x.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
        });
        CsvHelper.WriteAllRows(_attendancePath, AttendanceHeaders, rows);
    }
}
