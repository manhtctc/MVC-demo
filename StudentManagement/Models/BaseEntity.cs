using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Lớp cơ sở cho mọi thực thể (Entity) trong hệ thống.
/// Hỗ trợ LSP (Liskov Substitution Principle) và tái sử dụng trong Generic Repository.
/// </summary>
public abstract class BaseEntity
{
    [Key]
    public int Id { get; set; }

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
