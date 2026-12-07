using System.ComponentModel.DataAnnotations;

namespace StudentManagement.Models;

/// <summary>
/// Thực thể Khóa học.
/// </summary>
public class Course : BaseEntity
{
    [Required(ErrorMessage = "Mã khóa học không được để trống")]
    [StringLength(20)]
    [Display(Name = "Mã khóa học")]
    public string CourseCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tên khóa học không được để trống")]
    [StringLength(150)]
    [Display(Name = "Tên khóa học")]
    public string Title { get; set; } = string.Empty;

    [Range(1, 10, ErrorMessage = "Số tín chỉ phải từ 1 đến 10")]
    [Display(Name = "Số tín chỉ")]
    public int Credits { get; set; } = 3;

    [StringLength(500)]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    [Display(Name = "Giảng viên phụ trách")]
    public int? InstructorId { get; set; }

    public Instructor? Instructor { get; set; }

    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}
