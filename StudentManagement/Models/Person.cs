using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Lớp trừu tượng biểu diễn thông tin chung của con người (Sinh viên, Giảng viên).
/// Áp dụng LSP (Liskov Substitution Principle): Mọi lớp con (Student, Instructor)
/// đều có thể thay thế cho Person mà không làm thay đổi tính đúng đắn của chương trình.
/// </summary>
public abstract class Person : BaseEntity
{
    [Required(ErrorMessage = "Họ và tên không được để trống")]
    [StringLength(100)]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email không được để trống")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [StringLength(150)]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Số điện thoại không hợp lệ")]
    [StringLength(20)]
    [Display(Name = "Số điện thoại")]
    public string? PhoneNumber { get; set; }

    public abstract string GetRoleDescription();
}
