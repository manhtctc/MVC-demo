using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Thực thể Giảng viên.
/// Áp dụng SRP (Single Responsibility Principle) và LSP (kế thừa từ Person).
/// </summary>
public class Instructor : Person
{
    [Required(ErrorMessage = "Mã giảng viên không được để trống")]
    [StringLength(20)]
    [Display(Name = "Mã giảng viên")]
    public string InstructorCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Khoa/Bộ môn không được để trống")]
    [StringLength(100)]
    [Display(Name = "Khoa / Bộ môn")]
    public string Department { get; set; } = string.Empty;

    [StringLength(50)]
    [Display(Name = "Học hàm / Học vị")]
    public string AcademicTitle { get; set; } = "Thạc sĩ";

    public ICollection<Course> Courses { get; set; } = new List<Course>();

    public override string GetRoleDescription() => $"{AcademicTitle} ({InstructorCode}) - Khoa {Department}";
}
