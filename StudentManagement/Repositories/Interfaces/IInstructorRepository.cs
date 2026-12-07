using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

public interface IInstructorRepository : IRepository<Instructor>
{
    Task<Instructor?> GetWithCoursesAsync(int id);
    Task<bool> ExistsByCodeAsync(string instructorCode, int? excludeId = null);
    Task<bool> ExistsByEmailAsync(string email, int? excludeId = null);
}
