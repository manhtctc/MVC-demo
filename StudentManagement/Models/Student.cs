using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Thực thể Sinh viên.
/// Áp dụng SRP (Single Responsibility Principle): Chỉ chứa dữ liệu và thuộc tính của Sinh viên.
/// </summary>
public class Student : Person
{
    [Required(ErrorMessage = "Mã sinh viên không được để trống")]
    [StringLength(20)]
    [Display(Name = "Mã sinh viên")]
    public string StudentCode { get; set; } = string.Empty;

    [DataType(DataType.Date)]
    [Display(Name = "Ngày sinh")]
    public DateTime DateOfBirth { get; set; } = new DateTime(2004, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Required(ErrorMessage = "Chuyên ngành không được để trống")]
    [StringLength(100)]
    [Display(Name = "Chuyên ngành")]
    public string Major { get; set; } = string.Empty;

    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();

    public override string GetRoleDescription() => $"Sinh viên ({StudentCode}) - Ngành {Major}";
}
