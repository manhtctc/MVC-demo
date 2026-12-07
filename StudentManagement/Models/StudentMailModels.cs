namespace StudentManagement.Models;

public static class StudentMailEventType
{
    public const string Register = "Register";
    public const string Login = "Login";
    public const string EnrollmentApproved = "EnrollmentApproved";
    public const string EnrollmentRejected = "EnrollmentRejected";
    public const string CustomAdminNotice = "CustomAdminNotice";
}

public static class StudentMailStatus
{
    public const string DeliveredPortal = "DeliveredPortal";
    public const string Pending = "Pending";
    public const string Sent = "Sent";
    public const string Failed = "Failed";
    public const string NotConfigured = "NotConfigured";
}

public class StudentMailRecord
{
    public int Id { get; set; }
    public string LetterCode { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string StudentCode { get; set; } = string.Empty;
    public string EventType { get; set; } = StudentMailEventType.Register;
    public string AuthMethod { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string ExtraDetail { get; set; } = string.Empty;
    public string Status { get; set; } = StudentMailStatus.DeliveredPortal;
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public int AttemptCount { get; set; }
    public bool IsReadByStudent { get; set; }
}

public class StudentMailSettings
{
    public string SenderEmail { get; set; } = string.Empty;
    public string AppPassword { get; set; } = string.Empty;
    public string SenderDisplayName { get; set; } = "Ban Quản trị Hệ thống TCM.EDU";
    public string PortalBaseUrl { get; set; } = "http://localhost:5215";
    public string SmtpHost { get; set; } = "smtp.gmail.com";
    public int SmtpPort { get; set; } = 587;
    public bool AutoSendOnRegister { get; set; } = true;
    public bool AutoSendOnLogin { get; set; } = true;
    public bool AutoSendOnEnrollmentApproved { get; set; } = true;
}

public class EnrolledStudentOption
{
    public int StudentId { get; set; }
    public string StudentCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsGmail { get; set; }
    public bool HasEnrollment { get; set; }
    public int ApprovedCount { get; set; }
    public int PendingCount { get; set; }
    public string CourseSummary { get; set; } = string.Empty;
}

public class CourseRecipientOption
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int EnrolledStudentCount { get; set; }
    public int ApprovedStudentCount { get; set; }
    public int PendingStudentCount { get; set; }
}

public class AdminMailCenterViewModel
{
    public StudentMailSettings Settings { get; set; } = new();
    public bool HasAppPassword { get; set; }
    public bool IsConfigured { get; set; }
    public string ConfigSource { get; set; } = "Chưa cấu hình";
    public IReadOnlyList<StudentMailRecord> Records { get; set; } = Array.Empty<StudentMailRecord>();
    public IReadOnlyList<Student> GmailStudents { get; set; } = Array.Empty<Student>();
    public IReadOnlyList<EnrolledStudentOption> StudentRecipients { get; set; } = Array.Empty<EnrolledStudentOption>();
    public IReadOnlyList<CourseRecipientOption> CourseRecipients { get; set; } = Array.Empty<CourseRecipientOption>();

    public int EnrolledStudentCount => StudentRecipients.Count(s => s.HasEnrollment);
    public int TotalCount => Records.Count;
    public int PortalDeliveredCount => Records.Count;
    public int SentCount => Records.Count(r => r.Status == StudentMailStatus.Sent);
    public int ReadByStudentCount => Records.Count(r => r.IsReadByStudent);
    public int PendingCount => Records.Count(r => r.Status == StudentMailStatus.Pending);
    public int FailedCount => Records.Count(r => r.Status == StudentMailStatus.Failed);
    public int UnsentEmailCount => Records.Count(r =>
        r.Status != StudentMailStatus.Sent &&
        !string.IsNullOrWhiteSpace(r.Email) &&
        !r.Email.EndsWith("@student.edu.vn", StringComparison.OrdinalIgnoreCase) &&
        !r.Email.EndsWith("@university.edu.vn", StringComparison.OrdinalIgnoreCase));
}

public class StudentInboxViewModel
{
    public string StudentName { get; set; } = string.Empty;
    public string StudentCode { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string ActiveFilter { get; set; } = "all";
    public IReadOnlyList<StudentMailRecord> AllRecords { get; set; } = Array.Empty<StudentMailRecord>();
    public IReadOnlyList<StudentMailRecord> FilteredRecords { get; set; } = Array.Empty<StudentMailRecord>();

    public int TotalCount => AllRecords.Count;
    public int UnreadCount => AllRecords.Count(r => !r.IsReadByStudent);
    public int CourseNoticeCount => AllRecords.Count(r =>
        r.EventType == StudentMailEventType.EnrollmentApproved ||
        r.EventType == StudentMailEventType.EnrollmentRejected);
    public int AdminNoticeCount => AllRecords.Count(r => r.EventType == StudentMailEventType.CustomAdminNotice);
}
