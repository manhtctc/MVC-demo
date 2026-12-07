namespace StudentManagement.Models;

public class ChartSegmentItem
{
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
    public double Percent { get; set; }
    public string Color { get; set; } = "#2563eb";
}

public class CourseProgressSummary
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public string InstructorName { get; set; } = "Chưa phân công";
    public bool IsAssignedToCurrentInstructor { get; set; }
    public int ApprovedStudents { get; set; }
    public int GradedStudents { get; set; }
    public int UngradedStudents => Math.Max(0, ApprovedStudents - GradedStudents);
    public decimal? AverageGrade { get; set; }
    public int GradingPercent => ApprovedStudents <= 0
        ? 0
        : (int)Math.Round(GradedStudents * 100.0 / ApprovedStudents);
}

public class RecentServiceDashboardItem
{
    public int RequestId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class RecentPaymentDashboardItem
{
    public int PaymentId { get; set; }
    public string TransactionCode { get; set; } = string.Empty;
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime PaidAt { get; set; }
}

public class PendingEnrollmentDashboardItem
{
    public int EnrollmentId { get; set; }
    public string StudentCode { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public DateTime EnrollmentDate { get; set; }
}

public class InstructorWeeklySlotItem
{
    public string DayLabel { get; set; } = string.Empty;
    public int DayOrder { get; set; }
    public int SlotIndex { get; set; }
    public string SlotTime { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string Room { get; set; } = string.Empty;
}

public class DashboardViewModel
{
    public int TotalStudents { get; set; }
    public int TotalInstructors { get; set; }
    public int TotalCourses { get; set; }
    public int TotalEnrollments { get; set; }
    public string StorageMode { get; set; } = string.Empty;
    public IReadOnlyList<Person> DirectoryPeople { get; set; } = Array.Empty<Person>();
    public IReadOnlyList<Course> FeaturedCourses { get; set; } = Array.Empty<Course>();
    public bool DatabaseConnected { get; set; } = true;
    public string? DatabaseError { get; set; }

    // === Dữ liệu điều hành thực tế cho Admin & Giảng viên ===
    public string CurrentSemester { get; set; } = "HK1 2026-2027";
    public int PendingEnrollmentsCount { get; set; }
    public int PendingOnlineServicesCount { get; set; }
    public int WaitingPaymentServicesCount { get; set; }
    public int TotalServicesCount { get; set; }
    public int ClosedServicesCount { get; set; }

    // Sơ đồ cơ cấu trực quan (dữ liệu thật)
    public decimal? OverallAverageGrade { get; set; }
    public int OverallPassRatePercent { get; set; }
    public IReadOnlyList<ChartSegmentItem> GradeDistribution { get; set; } = Array.Empty<ChartSegmentItem>();
    public IReadOnlyList<ChartSegmentItem> MajorDistribution { get; set; } = Array.Empty<ChartSegmentItem>();
    public IReadOnlyList<ChartSegmentItem> ServiceStatusDistribution { get; set; } = Array.Empty<ChartSegmentItem>();

    // Thống kê tài chính / học phí (Admin)
    public decimal TuitionExpected { get; set; }
    public decimal TuitionCollected { get; set; }
    public decimal TuitionOutstanding => Math.Max(0m, TuitionExpected - TuitionCollected);
    public int TuitionCollectionPercent => TuitionExpected <= 0
        ? 0
        : Math.Min(100, (int)Math.Round(TuitionCollected * 100m / TuitionExpected));

    // Tiến độ giảng dạy & chấm điểm
    public IReadOnlyList<CourseProgressSummary> CourseProgressList { get; set; } = Array.Empty<CourseProgressSummary>();
    public IReadOnlyList<RecentServiceDashboardItem> RecentServices { get; set; } = Array.Empty<RecentServiceDashboardItem>();
    public IReadOnlyList<RecentPaymentDashboardItem> RecentPayments { get; set; } = Array.Empty<RecentPaymentDashboardItem>();
    public IReadOnlyList<PendingEnrollmentDashboardItem> PendingEnrollments { get; set; } = Array.Empty<PendingEnrollmentDashboardItem>();

    // Dữ liệu chuyên biệt cho Giảng viên (Instructor)
    public string? CurrentInstructorName { get; set; }
    public int InstructorCourseCount { get; set; }
    public int InstructorStudentCount { get; set; }
    public int InstructorUngradedCount { get; set; }
    public int InstructorPassedCount { get; set; }
    public int InstructorGradedCount { get; set; }
    public IReadOnlyList<InstructorWeeklySlotItem> InstructorSchedule { get; set; } = Array.Empty<InstructorWeeklySlotItem>();
}
