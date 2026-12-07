using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

/// <summary>
/// Áp dụng ISP (Interface Segregation Principle):
/// Giao diện chuyên biệt cho các thao tác thêm, cập nhật, xóa dữ liệu.
/// </summary>
public interface IWriteRepository<T> where T : BaseEntity
{
    Task AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(int id);
}
