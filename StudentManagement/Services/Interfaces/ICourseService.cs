using StudentManagement.Models;

namespace StudentManagement.Services.Interfaces;

public interface ICourseService
{
    Task<IEnumerable<Course>> GetAllCoursesAsync();
    Task<Course?> GetCourseByIdAsync(int id);
    Task<Course?> GetCourseDetailsAsync(int id);
    Task<(bool Success, string? ErrorMessage)> CreateCourseAsync(Course course);
    Task<(bool Success, string? ErrorMessage)> UpdateCourseAsync(Course course);
    Task<(bool Success, string? ErrorMessage)> AssignInstructorAsync(int courseId, int? instructorId);
    Task DeleteCourseAsync(int id);
}
