using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Services;

/// <summary>
/// Áp dụng SRP &amp; DIP cho nghiệp vụ quản lý Khóa học và Phân công Giảng viên.
/// </summary>
public class CourseService : ICourseService
{
    private readonly ICourseRepository _courseRepository;
    private readonly IInstructorRepository _instructorRepository;

    public CourseService(ICourseRepository courseRepository, IInstructorRepository instructorRepository)
    {
        _courseRepository = courseRepository;
        _instructorRepository = instructorRepository;
    }

    public Task<IEnumerable<Course>> GetAllCoursesAsync() =>
        _courseRepository.GetAllAsync();

    public Task<Course?> GetCourseByIdAsync(int id) =>
        _courseRepository.GetByIdAsync(id);

    public Task<Course?> GetCourseDetailsAsync(int id) =>
        _courseRepository.GetWithDetailsAsync(id);

    public async Task<(bool Success, string? ErrorMessage)> CreateCourseAsync(Course course)
    {
        course.CourseCode = course.CourseCode.Trim().ToUpperInvariant();

        if (await _courseRepository.ExistsByCodeAsync(course.CourseCode))
        {
            return (false, $"Mã khóa học '{course.CourseCode}' đã tồn tại.");
        }

        if (course.InstructorId.HasValue && await _instructorRepository.GetByIdAsync(course.InstructorId.Value) == null)
        {
            return (false, "Giảng viên được chọn không tồn tại.");
        }

        await _courseRepository.AddAsync(course);
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateCourseAsync(Course course)
    {
        course.CourseCode = course.CourseCode.Trim().ToUpperInvariant();

        if (await _courseRepository.ExistsByCodeAsync(course.CourseCode, course.Id))
        {
            return (false, $"Mã khóa học '{course.CourseCode}' đã thuộc về khóa học khác.");
        }

        if (course.InstructorId.HasValue && await _instructorRepository.GetByIdAsync(course.InstructorId.Value) == null)
        {
            return (false, "Giảng viên được chọn không tồn tại.");
        }

        await _courseRepository.UpdateAsync(course);
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> AssignInstructorAsync(int courseId, int? instructorId)
    {
        var course = await _courseRepository.GetByIdAsync(courseId);
        if (course == null)
        {
            return (false, "Không tìm thấy khóa học.");
        }

        if (instructorId.HasValue && await _instructorRepository.GetByIdAsync(instructorId.Value) == null)
        {
            return (false, "Giảng viên được chọn không tồn tại.");
        }

        course.InstructorId = instructorId;
        await _courseRepository.UpdateAsync(course);
        return (true, null);
    }

    public Task DeleteCourseAsync(int id) =>
        _courseRepository.DeleteAsync(id);
}
