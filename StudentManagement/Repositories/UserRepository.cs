using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

public class UserRepository : Repository<ApplicationUser>, IUserRepository
{
    public UserRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<ApplicationUser?> GetByUsernameOrEmailAsync(string usernameOrEmail)
    {
        var normalized = usernameOrEmail.Trim().ToLower();
        return await _dbSet.FirstOrDefaultAsync(u =>
            u.Username.ToLower() == normalized ||
            u.Email.ToLower() == normalized);
    }

    public async Task<bool> ExistsByUsernameAsync(string username)
    {
        var normalized = username.Trim().ToLower();
        return await _dbSet.AnyAsync(u => u.Username.ToLower() == normalized);
    }

    public async Task<bool> ExistsByEmailAsync(string email)
    {
        var normalized = email.Trim().ToLower();
        return await _dbSet.AnyAsync(u => u.Email.ToLower() == normalized);
    }
}
