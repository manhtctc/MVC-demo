using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

public class CourseRepository : Repository<Course>, ICourseRepository
{
    public CourseRepository(ApplicationDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Course>> GetAllAsync()
    {
        return await _dbSet
            .Include(c => c.Instructor)
            .Include(c => c.Enrollments)
            .AsNoTracking()
            .OrderBy(c => c.CourseCode)
            .ToListAsync();
    }

    public async Task<Course?> GetWithDetailsAsync(int id)
    {
        return await _dbSet
            .Include(c => c.Instructor)
            .Include(c => c.Enrollments)
                .ThenInclude(e => e.Student)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<bool> ExistsByCodeAsync(string courseCode, int? excludeId = null)
    {
        return await _dbSet.AnyAsync(c =>
            c.CourseCode.ToLower() == courseCode.ToLower() &&
            (!excludeId.HasValue || c.Id != excludeId.Value));
    }
}
