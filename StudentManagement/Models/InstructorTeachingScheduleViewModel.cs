namespace StudentManagement.Models;

public class InstructorTeachingScheduleViewModel
{
    public Instructor? CurrentInstructor { get; set; }
    public string InstructorCode { get; set; } = "GV";
    public string InstructorDisplayName { get; set; } = "Giảng viên";
    public string Department { get; set; } = string.Empty;
    public string CurrentSemester { get; set; } = "Fall 2026";

    public int SelectedYear { get; set; }
    public int SelectedWeek { get; set; }
    public DateTime WeekStart { get; set; }
    public int[] AvailableYears { get; set; } = Array.Empty<int>();
    public List<WeekOption> AvailableWeeks { get; set; } = new();

    public int PrevWeek { get; set; }
    public int PrevWeekYear { get; set; }
    public int NextWeek { get; set; }
    public int NextWeekYear { get; set; }
    public int CurrentWeekNumber { get; set; }
    public int CurrentWeekYear { get; set; }

    public int TotalAssignedCourses { get; set; }
    public int TotalWeeklySlots { get; set; }
    public int TotalApprovedStudents { get; set; }
    public int UngradedCount { get; set; }
    public int PendingRecoveryCount { get; set; }

    public List<TeachingSessionItem> Sessions { get; set; } = new();
    public List<TeachingCourseSummary> AssignedCourses { get; set; } = new();
}

public class TeachingSessionItem
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; }
    public string Room { get; set; } = string.Empty;
    public string SessionType { get; set; } = "Offline";
    public int StudentCount { get; set; }
    public int GradedCount { get; set; }
    public string SessionStatus { get; set; } = "Upcoming"; // Completed | Today | Upcoming
    public bool IsAttendanceTaken { get; set; }
    public int AttendancePresentCount { get; set; }
}

public class TeachingCourseSummary
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int Credits { get; set; }
    public int StudentCount { get; set; }
    public int GradedCount { get; set; }
    public int GradingPercent => StudentCount == 0 ? 100 : (int)Math.Round(GradedCount * 100.0 / StudentCount);
    public string ScheduleText { get; set; } = string.Empty;
    public string RoomsText { get; set; } = string.Empty;
}
