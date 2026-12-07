using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Thực thể người dùng hệ thống phục vụ xác thực và phân quyền (Admin, Instructor, Student).
/// Áp dụng SRP: Chỉ lưu trữ thông tin tài khoản và vai trò.
/// </summary>
public class ApplicationUser : BaseEntity
{
    [Required]
    [StringLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string Role { get; set; } = UserRoles.Student;
}
