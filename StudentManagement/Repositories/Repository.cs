using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

/// <summary>
/// Lớp Generic Repository cơ sở.
/// - SRP: Chỉ chịu trách nhiệm truy xuất dữ liệu qua Entity Framework Core.
/// - OCP: Các phương thức được đánh dấu virtual để lớp con có thể mở rộng (override)
///   mà không cần sửa đổi mã nguồn của lớp cơ sở.
/// - LSP: Mọi lớp kế thừa từ Repository&lt;T&gt; đều có thể thay thế cho IRepository&lt;T&gt; hoặc IReadRepository&lt;T&gt;.
/// </summary>
public class Repository<T> : IRepository<T> where T : BaseEntity
{
    protected readonly ApplicationDbContext _context;
    protected readonly DbSet<T> _dbSet;

    public Repository(ApplicationDbContext context)
    {
        _context = context;
        _dbSet = context.Set<T>();
    }

    public virtual async Task<IEnumerable<T>> GetAllAsync()
    {
        return await _dbSet.AsNoTracking().OrderByDescending(e => e.Id).ToListAsync();
    }

    public virtual async Task<T?> GetByIdAsync(int id)
    {
        return await _dbSet.FindAsync(id);
    }

    public virtual async Task AddAsync(T entity)
    {
        await _dbSet.AddAsync(entity);
        await _context.SaveChangesAsync();
    }

    public virtual async Task UpdateAsync(T entity)
    {
        _dbSet.Update(entity);
        await _context.SaveChangesAsync();
    }

    public virtual async Task DeleteAsync(int id)
    {
        var entity = await _dbSet.FindAsync(id);
        if (entity != null)
        {
            _dbSet.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }
}
