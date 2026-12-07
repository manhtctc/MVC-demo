using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

public interface INotificationRepository : IRepository<Notification>
{
    Task<IEnumerable<Notification>> GetByRoleAsync(string role);
    Task<int> GetUnreadCountByRoleAsync(string role);
    Task MarkAsReadByEnrollmentIdAsync(int enrollmentId);
}
