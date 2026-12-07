using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

/// <summary>
/// Giao diện Repository tổng hợp kế thừa từ IReadRepository và IWriteRepository.
/// </summary>
public interface IRepository<T> : IReadRepository<T>, IWriteRepository<T> where T : BaseEntity
{
}
