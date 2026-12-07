using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;
using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories;

public class NotificationRepository : Repository<Notification>, INotificationRepository
{
    public NotificationRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<IEnumerable<Notification>> GetByRoleAsync(string role) =>
        await _dbSet
            .Where(n => n.TargetRole == role)
            .OrderByDescending(n => n.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

    public async Task<int> GetUnreadCountByRoleAsync(string role) =>
        await _dbSet.CountAsync(n => n.TargetRole == role && !n.IsRead);

    public async Task MarkAsReadByEnrollmentIdAsync(int enrollmentId)
    {
        var items = await _dbSet.Where(n => n.RelatedEnrollmentId == enrollmentId && !n.IsRead).ToListAsync();
        foreach (var item in items)
        {
            item.IsRead = true;
        }
        if (items.Count > 0)
        {
            await _context.SaveChangesAsync();
        }
    }
}
