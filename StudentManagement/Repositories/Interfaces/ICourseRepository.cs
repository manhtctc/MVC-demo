using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

public interface ICourseRepository : IRepository<Course>
{
    Task<Course?> GetWithDetailsAsync(int id);
    Task<bool> ExistsByCodeAsync(string courseCode, int? excludeId = null);
}
