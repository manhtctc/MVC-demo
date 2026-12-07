using StudentManagement.Models;

namespace StudentManagement.Services.Interfaces;

/// <summary>
/// [SRP &amp; DIP] Dịch vụ quản lý Học phí, Dịch vụ trực tuyến &amp; Khôi phục điểm danh của Cổng Sinh viên (lưu CSV).
/// </summary>
public interface IStudentPortalService
{
    decimal DefaultFeePerCredit { get; }
    string CurrentSemester { get; }

    IReadOnlyList<(DayOfWeek Day, int Slot, string ClassCode, string Room, string Mode)> GetCourseWeeklyBlueprint(Course course);
    string GetSlotTimeLabel(int slotIndex);

    /// <summary>
    /// Xác định trạng thái điểm danh của một buổi học cụ thể, có đồng bộ với đơn khôi phục điểm danh (cả Dịch vụ trực tuyến).
    /// Trả về: "Pending" | "Attended" | "Absent" | "PendingRecovery" | "Restored" | "NotYet"
    /// </summary>
    string ResolveSessionAttendanceState(
        int studentId,
        Course course,
        string enrollmentStatus,
        DateTime sessionDate,
        int slotIndex,
        IReadOnlyList<AttendanceRecoveryRequest> studentRequests);

    bool IsDefaultAbsentSession(int studentId, Course course, DateTime sessionDate, int slotIndex);

    // ==================== HỌC PHÍ ====================
    Task<IReadOnlyList<TuitionPayment>> GetTuitionPaymentsByStudentAsync(int studentId);
    Task<IReadOnlyList<TuitionPayment>> GetAllTuitionPaymentsAsync();
    Task<(bool Success, string Message, TuitionPayment? Payment)> PayCourseTuitionAsync(
        int studentId,
        int courseId,
        decimal amount,
        string paymentMethod,
        string? note = null);
    Task<(bool Success, string Message, int PaidCoursesCount)> PayAllRemainingTuitionAsync(
        int studentId,
        IEnumerable<(int CourseId, decimal Amount)> unpaidCourses,
        string paymentMethod);

    // ==================== KHÔI PHỤC ĐIỂM DANH (LEGACY COMPAT) ====================
    Task<IReadOnlyList<AttendanceRecoveryRequest>> GetRecoveryRequestsByStudentAsync(int studentId);
    Task<IReadOnlyList<AttendanceRecoveryRequest>> GetAllRecoveryRequestsAsync();
    Task<int> GetPendingRecoveryCountAsync();
    Task<(bool Success, string Message)> CreateRecoveryRequestAsync(AttendanceRecoveryRequest request);
    Task<(bool Success, string Message)> CancelRecoveryRequestAsync(int requestId, int studentId);
    Task<(bool Success, string Message)> ReviewRecoveryRequestAsync(int requestId, bool approve, string? reviewerNote);

    // ==================== DỊCH VỤ TRỰC TUYẾN (12 DỊCH VỤ + LỊCH SỬ ĐĂNG KÝ) ====================
    IReadOnlyList<OnlineServiceDefinition> GetOnlineServiceCatalog();
    OnlineServiceDefinition? GetServiceDefinition(string serviceCode);
    Task<IReadOnlyList<OnlineServiceRequest>> GetOnlineServicesByStudentAsync(int studentId);
    Task<IReadOnlyList<OnlineServiceRequest>> GetAllOnlineServicesAsync();
    Task<int> GetPendingOnlineServiceCountAsync();
    Task<int> GetPendingOtherOnlineServiceCountAsync();
    Task<int> GetPendingAttendanceRecoveryCountForAdminAsync();
    Task<int> GetPendingAttendanceRecoveryCountForCoursesAsync(IEnumerable<int> courseIds);
    Task<(bool Success, string Message, OnlineServiceRequest? Created)> CreateOnlineServiceRequestAsync(OnlineServiceRequest request);
    Task<(bool Success, string Message)> PayOnlineServiceFeeAsync(int requestId, int studentId, string paymentMethod = "Chuyển khoản QR (VietQR)");
    Task<(bool Success, string Message)> CancelOnlineServiceRequestAsync(int requestId, int studentId);
    Task<(bool Success, string Message)> RateOnlineServiceRequestAsync(int requestId, int studentId, int rating, string? comment);
    Task<(bool Success, string Message)> ReviewOnlineServiceRequestAsync(int requestId, bool approve, string? notificationMessage);
    Task<(bool Success, string Message)> InstructorConfirmAttendanceRecoveryAsync(int requestId, string instructorDisplayName, bool confirm, string? note);
    Task<(bool Success, string Message)> AdminReviewAttendanceRecoveryAsync(int requestId, bool approve, string? note);

    // ==================== ĐIỂM DANH LỚP HỌC (GIẢNG VIÊN / ADMIN) ====================
    Task<IReadOnlyList<AttendanceRecord>> GetAttendanceByCourseAsync(int courseId);
    Task<IReadOnlyList<AttendanceRecord>> GetAttendanceBySessionAsync(int courseId, DateTime sessionDate, int slotIndex);
    Task<IReadOnlyList<AttendanceRecord>> GetAttendanceByStudentAsync(int studentId);
    Task<(bool Success, string Message, int PresentCount, int AbsentCount, int LateCount, int ExcusedCount)> SaveSessionAttendanceAsync(
        int courseId,
        DateTime sessionDate,
        int slotIndex,
        string markedBy,
        IReadOnlyList<(int StudentId, string Status, string? Note)> entries);
}
