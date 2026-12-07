using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

public class NewStudentEnrollmentInput
{
    [Required(ErrorMessage = "Vui lòng nhập họ và tên")]
    [StringLength(100)]
    [Display(Name = "Họ và tên người học")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập Email")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [StringLength(150)]
    [Display(Name = "Email liên hệ")]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Số điện thoại không hợp lệ")]
    [StringLength(20)]
    [Display(Name = "Số điện thoại")]
    public string? PhoneNumber { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Ngày sinh")]
    public DateTime DateOfBirth { get; set; } = new DateTime(2005, 1, 1);

    [Required(ErrorMessage = "Vui lòng nhập chuyên ngành / định hướng")]
    [StringLength(100)]
    [Display(Name = "Chuyên ngành")]
    public string Major { get; set; } = "Công nghệ Thông tin";

    [Required(ErrorMessage = "Vui lòng chọn khóa học muốn đăng ký")]
    [Display(Name = "Khóa học đăng ký")]
    public int CourseId { get; set; }
}

public class NewCourseEnrollmentViewModel
{
    public NewStudentEnrollmentInput Form { get; set; } = new();
    public IReadOnlyList<Course> Courses { get; set; } = Array.Empty<Course>();
    public Student? CurrentStudent { get; set; }
    public IReadOnlyList<Student> AllStudents { get; set; } = Array.Empty<Student>();
    public HashSet<int> EnrolledCourseIds { get; set; } = new();
    public Dictionary<int, string> CourseStatuses { get; set; } = new();
}

public class AdminApprovalsViewModel
{
    public IReadOnlyList<Enrollment> PendingEnrollments { get; set; } = Array.Empty<Enrollment>();
    public IReadOnlyList<Enrollment> ProcessedEnrollments { get; set; } = Array.Empty<Enrollment>();
    public IReadOnlyList<Notification> Notifications { get; set; } = Array.Empty<Notification>();
}
