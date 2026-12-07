using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Trạng thái thanh toán học phí.
/// </summary>
public static class TuitionStatus
{
    public const string Unpaid = "Unpaid";
    public const string Paid = "Paid";
}

/// <summary>
/// Bản ghi thanh toán học phí của sinh viên theo học phần (lưu CSV: App_Data/csv/tuition_payments.csv).
/// </summary>
public class TuitionPayment : BaseEntity
{
    public int StudentId { get; set; }
    public int CourseId { get; set; }
    public string Semester { get; set; } = "HK1 2026-2027";
    public decimal Amount { get; set; }
    public string Status { get; set; } = TuitionStatus.Paid;
    public string PaymentMethod { get; set; } = "Chuyển khoản QR";
    public string TransactionCode { get; set; } = string.Empty;
    public DateTime? PaidAt { get; set; }
    public string? Note { get; set; }
}

public class TuitionCourseItem
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount => Credits * UnitPrice;
    public string EnrollmentStatus { get; set; } = Models.EnrollmentStatus.Approved;
    public string PaymentStatus { get; set; } = TuitionStatus.Unpaid;
    public string? PaymentMethod { get; set; }
    public string? TransactionCode { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime DueDate { get; set; }
}

public class StudentTuitionViewModel
{
    public Student? CurrentStudent { get; set; }
    public string Semester { get; set; } = "HK1 2026-2027";
    public decimal FeePerCredit { get; set; } = 680_000m;
    public DateTime PaymentDeadline { get; set; }
    public IReadOnlyList<TuitionCourseItem> Items { get; set; } = Array.Empty<TuitionCourseItem>();
    public IReadOnlyList<OnlineServiceRequest> PendingServiceDebts { get; set; } = Array.Empty<OnlineServiceRequest>();
    public IReadOnlyList<TuitionPayment> Transactions { get; set; } = Array.Empty<TuitionPayment>();
    public Dictionary<int, Course> CourseLookup { get; set; } = new();

    public int TotalCredits => Items.Sum(i => i.Credits);
    public decimal TotalServiceDebt => PendingServiceDebts.Sum(s => s.Fee);
    public decimal TotalAmount => Items.Sum(i => i.Amount) + TotalServiceDebt;
    public decimal PaidAmount => Items.Where(i => i.PaymentStatus == TuitionStatus.Paid).Sum(i => i.Amount);
    public decimal RemainingAmount => Math.Max(0m, TotalAmount - PaidAmount);
    public int PaidCount => Items.Count(i => i.PaymentStatus == TuitionStatus.Paid);
    public int UnpaidCount => Items.Count(i => i.PaymentStatus != TuitionStatus.Paid) + PendingServiceDebts.Count;
}

public class AdminTuitionRow
{
    public int? PaymentId { get; set; }
    public int StudentId { get; set; }
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public decimal Amount { get; set; }
    public string PaymentStatus { get; set; } = TuitionStatus.Unpaid;
    public string? PaymentMethod { get; set; }
    public string? TransactionCode { get; set; }
    public DateTime? PaidAt { get; set; }
}

public class AdminTuitionOverviewViewModel
{
    public string Semester { get; set; } = "HK1 2026-2027";
    public decimal FeePerCredit { get; set; } = 680_000m;
    public IReadOnlyList<AdminTuitionRow> Rows { get; set; } = Array.Empty<AdminTuitionRow>();
    public decimal TotalExpected => Rows.Sum(r => r.Amount);
    public decimal TotalCollected => Rows.Where(r => r.PaymentStatus == TuitionStatus.Paid).Sum(r => r.Amount);
    public decimal TotalOutstanding => Math.Max(0m, TotalExpected - TotalCollected);
}

public class TuitionReceiptLine
{
    public int Index { get; set; }
    public string TransactionCode { get; set; } = string.Empty;
    public string Category { get; set; } = "Học phí";
    public string Description { get; set; } = string.Empty;
    public string Semester { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public DateTime PaidAt { get; set; }
    public decimal Amount { get; set; }
}

public class TuitionReceiptViewModel
{
    public Student? CurrentStudent { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public string Semester { get; set; } = "HK1 2026-2027";
    public DateTime IssuedAt { get; set; } = DateTime.Now;
    public bool IsSingleReceipt { get; set; }
    public IReadOnlyList<TuitionReceiptLine> Lines { get; set; } = Array.Empty<TuitionReceiptLine>();
    public decimal TotalPaid => Lines.Sum(l => l.Amount);
    public string TotalInWords { get; set; } = string.Empty;
}

/// <summary>
/// Trạng thái xử lý yêu cầu khôi phục điểm danh.
/// </summary>
public static class AttendanceRecoveryStatus
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

/// <summary>
/// Đơn yêu cầu khôi phục điểm danh (lưu CSV: App_Data/csv/attendance_recoveries.csv).
/// </summary>
public class AttendanceRecoveryRequest : BaseEntity
{
    public int StudentId { get; set; }
    public int CourseId { get; set; }
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; } = 1;
    public string Room { get; set; } = string.Empty;
    public string ReasonCategory { get; set; } = string.Empty;
    public string ReasonDetail { get; set; } = string.Empty;
    public string? EvidenceNote { get; set; }
    public string Status { get; set; } = AttendanceRecoveryStatus.Pending;
    public string? ReviewerNote { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public class AttendanceCourseSummary
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string InstructorName { get; set; } = string.Empty;
    public int TotalPlannedSessions { get; set; }
    public int AttendedCount { get; set; }
    public int RestoredCount { get; set; }
    public int AbsentCount { get; set; }
    public int PendingRecoveryCount { get; set; }
    public double AbsentPercent => TotalPlannedSessions <= 0
        ? 0
        : Math.Round((double)AbsentCount * 100.0 / TotalPlannedSessions, 1);
}

public class RecoverableSessionItem
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string InstructorName { get; set; } = string.Empty;
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; }
    public string SlotTimeLabel { get; set; } = string.Empty;
    public string Room { get; set; } = string.Empty;
    public string State { get; set; } = "Absent"; // Absent | PendingRecovery | Restored | Rejected
    public int? RequestId { get; set; }
}

public class AttendanceRecoveryInput
{
    [Required(ErrorMessage = "Vui lòng chọn học phần")]
    [Display(Name = "Học phần")]
    public int CourseId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày học")]
    [DataType(DataType.Date)]
    [Display(Name = "Ngày học")]
    public DateTime SessionDate { get; set; } = DateTime.Today.AddDays(-1);

    [Range(1, 6, ErrorMessage = "Ca học phải từ Slot 1 đến Slot 6")]
    [Display(Name = "Ca học (Slot)")]
    public int SlotIndex { get; set; } = 1;

    [StringLength(60)]
    [Display(Name = "Phòng học")]
    public string Room { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn nhóm lý do")]
    [StringLength(120)]
    [Display(Name = "Nhóm lý do")]
    public string ReasonCategory { get; set; } = "Lỗi điểm danh / Có mặt thực tế";

    [Required(ErrorMessage = "Vui lòng nhập nội dung giải trình chi tiết")]
    [StringLength(500, MinimumLength = 10, ErrorMessage = "Giải trình cần ít nhất 10 ký tự")]
    [Display(Name = "Nội dung giải trình")]
    public string ReasonDetail { get; set; } = string.Empty;

    [StringLength(250)]
    [Display(Name = "Minh chứng đính kèm / Ghi chú xác minh")]
    public string? EvidenceNote { get; set; }
}

public class StudentAttendanceRecoveryViewModel
{
    public Student? CurrentStudent { get; set; }
    public IReadOnlyList<AttendanceCourseSummary> CourseSummaries { get; set; } = Array.Empty<AttendanceCourseSummary>();
    public IReadOnlyList<RecoverableSessionItem> AbsentSessions { get; set; } = Array.Empty<RecoverableSessionItem>();
    public IReadOnlyList<AttendanceRecoveryRequest> Requests { get; set; } = Array.Empty<AttendanceRecoveryRequest>();
    public IReadOnlyList<Course> EnrolledCourses { get; set; } = Array.Empty<Course>();
    public Dictionary<int, Course> CourseLookup { get; set; } = new();
    public AttendanceRecoveryInput Form { get; set; } = new();

    public int TotalAbsent => CourseSummaries.Sum(c => c.AbsentCount);
    public int TotalRestored => Requests.Count(r => r.Status == AttendanceRecoveryStatus.Approved);
    public int TotalPending => Requests.Count(r => r.Status == AttendanceRecoveryStatus.Pending);
}

public class AdminAttendanceRecoveryItem
{
    public AttendanceRecoveryRequest Request { get; set; } = new();
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string SlotTimeLabel { get; set; } = string.Empty;
}

public class AdminAttendanceRecoveryViewModel
{
    public IReadOnlyList<AdminAttendanceRecoveryItem> PendingRequests { get; set; } = Array.Empty<AdminAttendanceRecoveryItem>();
    public IReadOnlyList<AdminAttendanceRecoveryItem> ProcessedRequests { get; set; } = Array.Empty<AdminAttendanceRecoveryItem>();
}
