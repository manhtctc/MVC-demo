using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// [SRP] Thực thể Thông báo gửi tới Admin (hoặc người dùng) khi có yêu cầu đăng ký khóa học mới.
/// </summary>
public class Notification : BaseEntity
{
    [Required]
    [StringLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string Message { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string TargetRole { get; set; } = UserRoles.Admin;

    public int? RelatedEnrollmentId { get; set; }

    public bool IsRead { get; set; }
}
