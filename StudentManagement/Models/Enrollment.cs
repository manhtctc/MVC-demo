using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Trạng thái xác nhận đăng ký khóa học (do Admin phê duyệt).
/// </summary>
public static class EnrollmentStatus
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

/// <summary>
/// Thực thể Đăng ký học phần (liên kết nhiều-nhiều giữa Sinh viên và Khóa học, kèm Điểm số và Trạng thái duyệt).
/// </summary>
public class Enrollment : BaseEntity
{
    [Required]
    [Display(Name = "Sinh viên")]
    public int StudentId { get; set; }

    public Student? Student { get; set; }

    [Required]
    [Display(Name = "Khóa học")]
    public int CourseId { get; set; }

    public Course? Course { get; set; }

    [Display(Name = "Ngày đăng ký")]
    public DateTime EnrollmentDate { get; set; } = DateTime.UtcNow;

    [Range(0.0, 10.0, ErrorMessage = "Điểm số phải từ 0.0 đến 10.0")]
    [Display(Name = "Điểm tổng kết (Hệ 10)")]
    public decimal? Grade { get; set; }

    [Required]
    [StringLength(20)]
    [Display(Name = "Trạng thái")]
    public string Status { get; set; } = EnrollmentStatus.Approved;
}
