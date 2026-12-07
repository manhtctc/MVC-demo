namespace StudentManagement.Models;

/// <summary>
/// ViewModel cho trang Lịch học &amp; Thời khóa biểu theo tuần (phong cách FPT / BTEC Weekly Timetable).
/// </summary>
public class StudentScheduleViewModel
{
    public Student? CurrentStudent { get; set; }
    public int SelectedYear { get; set; }
    public int SelectedWeek { get; set; }
    public DateTime WeekStart { get; set; }
    public IReadOnlyList<int> AvailableYears { get; set; } = Array.Empty<int>();
    public IReadOnlyList<WeekOption> AvailableWeeks { get; set; } = Array.Empty<WeekOption>();
    public IReadOnlyList<ScheduleSessionItem> Sessions { get; set; } = Array.Empty<ScheduleSessionItem>();
    public IReadOnlyList<EnrolledCourseScheduleSummary> CourseSummaries { get; set; } = Array.Empty<EnrolledCourseScheduleSummary>();

    public int TotalCredits => CourseSummaries
        .Where(c => c.Status == EnrollmentStatus.Approved)
        .Sum(c => c.Credits);

    public int ApprovedCourseCount => CourseSummaries
        .Count(c => c.Status == EnrollmentStatus.Approved);

    public int PendingCourseCount => CourseSummaries
        .Count(c => c.Status == EnrollmentStatus.Pending);
}

public class WeekOption
{
    public int WeekNumber { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Label => $"{StartDate:dd/MM} đến {EndDate:dd/MM}";
}

public class ScheduleSessionItem
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string ClassCode { get; set; } = "TCM01";
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public string InstructorName { get; set; } = "Đang phân công";
    public DayOfWeek DayOfWeek { get; set; }
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; } // 1..6
    public string Room { get; set; } = string.Empty;
    public string SessionType { get; set; } = "Offline";
    public string EnrollmentStatus { get; set; } = Models.EnrollmentStatus.Approved;
    public string AttendanceState { get; set; } = "NotYet"; // Attended | NotYet | Pending
}

public class EnrolledCourseScheduleSummary
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public string InstructorName { get; set; } = "Đang phân công";
    public string ScheduleText { get; set; } = string.Empty;
    public string RoomsText { get; set; } = string.Empty;
    public string Status { get; set; } = EnrollmentStatus.Approved;
}
