using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

public class StudentRepository : Repository<Student>, IStudentRepository
{
    public StudentRepository(ApplicationDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Student>> GetAllAsync()
    {
        return await _dbSet
            .Include(s => s.Enrollments)
            .AsNoTracking()
            .OrderBy(s => s.StudentCode)
            .ToListAsync();
    }

    public async Task<Student?> GetWithEnrollmentsAsync(int id)
    {
        return await _dbSet
            .Include(s => s.Enrollments)
                .ThenInclude(e => e.Course)
                    .ThenInclude(c => c!.Instructor)
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task<bool> ExistsByCodeAsync(string studentCode, int? excludeId = null)
    {
        return await _dbSet.AnyAsync(s =>
            s.StudentCode.ToLower() == studentCode.ToLower() &&
            (!excludeId.HasValue || s.Id != excludeId.Value));
    }

    public async Task<bool> ExistsByEmailAsync(string email, int? excludeId = null)
    {
        return await _dbSet.AnyAsync(s =>
            s.Email.ToLower() == email.ToLower() &&
            (!excludeId.HasValue || s.Id != excludeId.Value));
    }
}
