using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

public class InstructorRepository : Repository<Instructor>, IInstructorRepository
{
    public InstructorRepository(ApplicationDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Instructor>> GetAllAsync()
    {
        return await _dbSet
            .Include(i => i.Courses)
            .AsNoTracking()
            .OrderBy(i => i.InstructorCode)
            .ToListAsync();
    }

    public async Task<Instructor?> GetWithCoursesAsync(int id)
    {
        return await _dbSet
            .Include(i => i.Courses)
                .ThenInclude(c => c.Enrollments)
            .FirstOrDefaultAsync(i => i.Id == id);
    }

    public async Task<bool> ExistsByCodeAsync(string instructorCode, int? excludeId = null)
    {
        return await _dbSet.AnyAsync(i =>
            i.InstructorCode.ToLower() == instructorCode.ToLower() &&
            (!excludeId.HasValue || i.Id != excludeId.Value));
    }

    public async Task<bool> ExistsByEmailAsync(string email, int? excludeId = null)
    {
        return await _dbSet.AnyAsync(i =>
            i.Email.ToLower() == email.ToLower() &&
            (!excludeId.HasValue || i.Id != excludeId.Value));
    }
}
