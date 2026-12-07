using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Trạng thái vòng đời của một đơn Dịch vụ trực tuyến.
/// </summary>
public static class OnlineServiceStatus
{
    public const string WaitingPayment = "WaitingPayment";           // Chờ thanh toán (có phí)
    public const string Processing = "Processing";                   // Chờ xử lý (Khôi phục ĐD: Chờ GV xác nhận)
    public const string InstructorConfirmed = "InstructorConfirmed"; // Khôi phục ĐD: GV đã xác nhận, chờ Admin phê duyệt
    public const string Closed = "Close";                            // Đã hoàn thành / Đồng ý yêu cầu
    public const string Rejected = "Rejected";                       // Đã từ chối
    public const string Cancelled = "Cancelled";                     // Sinh viên đã hủy
}

/// <summary>
/// Định nghĩa một mục trong Danh sách các Dịch vụ trực tuyến (12 dịch vụ chuẩn).
/// </summary>
public class OnlineServiceDefinition
{
    public int Order { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal BaseFee { get; set; }
    public bool FeePerCredit { get; set; }
    public bool RequiresCourse { get; set; }
    public bool IsAttendanceRecovery { get; set; }
    public bool SupportsAttachment { get; set; }
}

/// <summary>
/// Đơn đăng ký Dịch vụ trực tuyến của Sinh viên (lưu CSV: App_Data/csv/online_services.csv).
/// </summary>
public class OnlineServiceRequest : BaseEntity
{
    public string OrderCode { get; set; } = string.Empty; // VD: #16608
    public int StudentId { get; set; }
    public string ServiceCode { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public int? CourseId { get; set; }
    public DateTime? SessionDate { get; set; }
    public int? SlotIndex { get; set; }
    public string? Room { get; set; }
    public decimal Fee { get; set; }
    public bool IsPaid { get; set; }
    public string Details { get; set; } = string.Empty;
    public string? AttachmentName { get; set; }
    public string Status { get; set; } = OnlineServiceStatus.Processing;
    public string NotificationMessage { get; set; } = string.Empty;
    public DateTime? CompletedAt { get; set; }
    public int? Rating { get; set; } // 1..5 sao
    public string? RatingComment { get; set; }
}

public class CreateOnlineServiceRequestInput
{
    [Required(ErrorMessage = "Vui lòng chọn dịch vụ")]
    public string ServiceCode { get; set; } = string.Empty;

    public int? CourseId { get; set; }
    public DateTime? SessionDate { get; set; }
    public int? SlotIndex { get; set; }
    public string? Room { get; set; }
    public string? ExtraOption { get; set; } // Ngành mới / Cơ sở mới / Lý do / Mục đích...

    [Required(ErrorMessage = "Vui lòng nhập nội dung yêu cầu / giải trình")]
    [StringLength(600, MinimumLength = 5, ErrorMessage = "Nội dung yêu cầu cần tối thiểu 5 ký tự")]
    public string Details { get; set; } = string.Empty;

    [StringLength(250)]
    public string? EvidenceNote { get; set; }
}

public class OnlineServiceCatalogViewModel
{
    public Student? CurrentStudent { get; set; }
    public IReadOnlyList<OnlineServiceDefinition> Services { get; set; } = Array.Empty<OnlineServiceDefinition>();
    public IReadOnlyList<Course> EnrolledCourses { get; set; } = Array.Empty<Course>();
    public IReadOnlyList<Course> AllCourses { get; set; } = Array.Empty<Course>();
    public IReadOnlyList<RecoverableSessionItem> AbsentSessions { get; set; } = Array.Empty<RecoverableSessionItem>();
    public decimal FeePerCredit { get; set; } = 680_000m;
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;

    // Tự động mở modal khi đi từ Lịch học (link Khôi phục)
    public string? AutoOpenServiceCode { get; set; }
    public int? PrefillCourseId { get; set; }
    public DateTime? PrefillSessionDate { get; set; }
    public int? PrefillSlot { get; set; }
    public string? PrefillRoom { get; set; }
}

public class OnlineServiceHistoryViewModel
{
    public Student? CurrentStudent { get; set; }
    public IReadOnlyList<OnlineServiceRequest> Requests { get; set; } = Array.Empty<OnlineServiceRequest>();
    public Dictionary<int, Course> CourseLookup { get; set; } = new();
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public int TotalCount { get; set; }
    public int WaitingPaymentCount { get; set; }
}

public class AdminOnlineServiceRow
{
    public OnlineServiceRequest Request { get; set; } = new();
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public string? CourseLabel { get; set; }
}

public class AdminOnlineServiceManageViewModel
{
    public IReadOnlyList<AdminOnlineServiceRow> PendingRows { get; set; } = Array.Empty<AdminOnlineServiceRow>();
    public IReadOnlyList<AdminOnlineServiceRow> ProcessedRows { get; set; } = Array.Empty<AdminOnlineServiceRow>();
    public int PendingAttendanceRecoveryCount { get; set; }
}

public class AttendanceRecoveryManageRow
{
    public OnlineServiceRequest Request { get; set; } = new();
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string InstructorName { get; set; } = "Chưa phân công";
    public int? CourseInstructorId { get; set; }
}

public class AttendanceRecoveryManageViewModel
{
    public bool IsAdmin { get; set; }
    public string CurrentActorName { get; set; } = string.Empty;
    public IReadOnlyList<AttendanceRecoveryManageRow> WaitingInstructorRows { get; set; } = Array.Empty<AttendanceRecoveryManageRow>();
    public IReadOnlyList<AttendanceRecoveryManageRow> WaitingAdminRows { get; set; } = Array.Empty<AttendanceRecoveryManageRow>();
    public IReadOnlyList<AttendanceRecoveryManageRow> ProcessedRows { get; set; } = Array.Empty<AttendanceRecoveryManageRow>();
}

/// <summary>
/// Input &amp; ViewModel cho trang riêng ĐĂNG KÝ XÁC NHẬN SINH VIÊN (/OnlineServices/StudentConfirmation).
/// </summary>
public class StudentConfirmationInput
{
    [Required(ErrorMessage = "Vui lòng chọn mục đích xác nhận")]
    [Display(Name = "Mục đích")]
    public string Purpose { get; set; } = "Hoãn nghĩa vụ";

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại liên hệ")]
    [StringLength(20, MinimumLength = 8, ErrorMessage = "Số điện thoại không hợp lệ")]
    [Display(Name = "Số điện thoại")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn loại xác nhận")]
    [Display(Name = "Loại xác nhận")]
    public string ConfirmationType { get; set; } = "Xác nhận theo mẫu nhà trường";

    [Required(ErrorMessage = "Vui lòng chọn hình thức nhận kết quả")]
    [Display(Name = "Hình thức nhận kết quả")]
    public string DeliveryMethod { get; set; } = "Nhận trực tiếp tại phòng DVSV";

    [StringLength(500, ErrorMessage = "Nội dung ghi chú không được vượt quá 500 ký tự")]
    [Display(Name = "Ghi chú / Mô tả")]
    public string? Description { get; set; }
}

public class StudentConfirmationViewModel
{
    public Student? CurrentStudent { get; set; }
    public string ServicePeriod { get; set; } = "Fall 2026";
    public string StudentStatusLabel { get; set; } = "HD (Học đi)";
    public decimal AccountBalance { get; set; } = 0m;
    public string LegalEntity { get; set; } = "Trường";
    public decimal DefaultServiceFee { get; set; } = 20_000m;
    public StudentConfirmationInput Form { get; set; } = new();
}

/// <summary>
/// Input &amp; ViewModel cho trang chuyên biệt KHÔI PHỤC ĐIỂM DANH (/OnlineServices/AttendanceRecoveryForm).
/// </summary>
public class AttendanceRecoveryPageInput
{
    [Required(ErrorMessage = "Vui lòng chọn môn xin điểm danh")]
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn môn xin điểm danh")]
    [Display(Name = "Môn xin điểm danh")]
    public int CourseId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn lớp xin điểm danh")]
    [Display(Name = "Lớp xin điểm danh")]
    public string ClassCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn ngày xin điểm danh")]
    [Display(Name = "Ngày xin điểm danh")]
    public string SessionDate { get; set; } = string.Empty;

    [Range(1, 6, ErrorMessage = "Vui lòng chọn slot xin điểm danh")]
    [Display(Name = "Slot xin điểm danh")]
    public int SlotIndex { get; set; } = 1;

    [Required(ErrorMessage = "Vui lòng chọn Account Giảng viên")]
    [Display(Name = "Account Giảng viên")]
    public string InstructorAccount { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn Tên Giảng viên")]
    [Display(Name = "Tên Giảng viên")]
    public string InstructorName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại liên hệ")]
    [StringLength(20, MinimumLength = 8, ErrorMessage = "Số điện thoại không hợp lệ")]
    [Display(Name = "Số điện thoại")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng ghi rõ lý do xin khôi phục điểm danh")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "Lý do cần từ 5 đến 500 ký tự")]
    [Display(Name = "Lý do")]
    public string Reason { get; set; } = string.Empty;
}

public class AttendanceDateOption
{
    public string IsoDate { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int DefaultSlot { get; set; } = 1;
    public string Room { get; set; } = string.Empty;
    public bool IsAbsent { get; set; }
}

public class AttendanceCourseOption
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string InstructorAccount { get; set; } = string.Empty;
    public string InstructorName { get; set; } = string.Empty;
    public List<AttendanceDateOption> Dates { get; set; } = new();
}

public class AttendanceRecoveryPageViewModel
{
    public Student? CurrentStudent { get; set; }
    public string ServicePeriod { get; set; } = "Fall 2026";
    public string StudentStatusLabel { get; set; } = "HD (Học đi)";
    public decimal AccountBalance { get; set; } = 0m;
    public IReadOnlyList<AttendanceCourseOption> CourseOptions { get; set; } = Array.Empty<AttendanceCourseOption>();
    public AttendanceRecoveryPageInput Form { get; set; } = new();
}
