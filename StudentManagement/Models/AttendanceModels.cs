using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Các trạng thái điểm danh của sinh viên trong một buổi học.
/// </summary>
public static class AttendanceRecordStatus
{
    public const string Present = "Present";   // Có mặt
    public const string Absent = "Absent";     // Vắng mặt
    public const string Late = "Late";         // Đi muộn
    public const string Excused = "Excused";   // Nghỉ có phép

    public static readonly string[] All = { Present, Absent, Late, Excused };

    public static string Normalize(string? status) => (status ?? string.Empty).Trim() switch
    {
        Present => Present,
        Absent => Absent,
        Late => Late,
        Excused => Excused,
        _ => Present
    };
}

/// <summary>
/// Bản ghi điểm danh thực tế do Giảng viên / Admin lưu (CSV: App_Data/csv/attendance_records.csv).
/// </summary>
public class AttendanceRecord : BaseEntity
{
    public int CourseId { get; set; }
    public int StudentId { get; set; }
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; } = 1;
    public string Status { get; set; } = AttendanceRecordStatus.Present;
    public string? Note { get; set; }
    public string MarkedBy { get; set; } = string.Empty;
    public DateTime MarkedAt { get; set; } = DateTime.Now;
}

public class StudentAttendanceRow
{
    public int StudentId { get; set; }
    public string StudentCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Status { get; set; } = AttendanceRecordStatus.Present;
    public string? Note { get; set; }
    public bool IsSaved { get; set; }
    public int TotalPresentSessions { get; set; }
    public int TotalAbsentSessions { get; set; }
    public int TotalLateOrExcusedSessions { get; set; }
    public int TotalRecordedSessions => TotalPresentSessions + TotalAbsentSessions + TotalLateOrExcusedSessions;
}

public class ScheduledSessionQuickPick
{
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; }
    public string DayLabel { get; set; } = string.Empty;
    public string Room { get; set; } = string.Empty;
    public bool IsTaken { get; set; }
    public bool IsSelected { get; set; }
}

public class AttendanceSessionHistoryItem
{
    public DateTime SessionDate { get; set; }
    public int SlotIndex { get; set; }
    public string SlotTimeLabel { get; set; } = string.Empty;
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public int LateCount { get; set; }
    public int ExcusedCount { get; set; }
    public int TotalCount => PresentCount + AbsentCount + LateCount + ExcusedCount;
    public string MarkedBy { get; set; } = string.Empty;
    public DateTime LastMarkedAt { get; set; }
}

public class CourseAttendanceViewModel
{
    public Course? SelectedCourse { get; set; }
    public IReadOnlyList<Course> AvailableCourses { get; set; } = Array.Empty<Course>();
    public string InstructorDisplayName { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool CanEditSelectedCourse { get; set; }

    public DateTime SessionDate { get; set; } = DateTime.Today;
    public int SlotIndex { get; set; } = 1;
    public string SlotTimeLabel { get; set; } = string.Empty;
    public string Room { get; set; } = string.Empty;
    public string ClassCode { get; set; } = string.Empty;

    public bool IsAlreadyTaken { get; set; }
    public string? LastMarkedBy { get; set; }
    public DateTime? LastMarkedAt { get; set; }

    public List<ScheduledSessionQuickPick> WeeklyQuickPicks { get; set; } = new();
    public List<StudentAttendanceRow> Students { get; set; } = new();
    public List<AttendanceSessionHistoryItem> RecentSessions { get; set; } = new();

    public int TotalStudents => Students.Count;
    public int PresentCount => Students.Count(s => s.Status == AttendanceRecordStatus.Present);
    public int AbsentCount => Students.Count(s => s.Status == AttendanceRecordStatus.Absent);
    public int LateOrExcusedCount => Students.Count(s => s.Status == AttendanceRecordStatus.Late || s.Status == AttendanceRecordStatus.Excused);
}

public class StudentAttendanceEntryInput
{
    public int StudentId { get; set; }
    public string Status { get; set; } = AttendanceRecordStatus.Present;
    [StringLength(200)]
    public string? Note { get; set; }
}

public class SaveCourseAttendanceInput
{
    public int CourseId { get; set; }
    public DateTime SessionDate { get; set; } = DateTime.Today;
    public int SlotIndex { get; set; } = 1;
    public bool NotifyAbsentStudents { get; set; }
    public List<StudentAttendanceEntryInput> Entries { get; set; } = new();
}
