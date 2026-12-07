using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

/// <summary>
/// Áp dụng ISP (Interface Segregation Principle):
/// Tách biệt các thao tác chỉ đọc (Read-only) để những thành phần chỉ cần truy vấn dữ liệu
/// (như Dashboard, Báo cáo) không bị phụ thuộc vào các phương thức ghi/xóa.
/// </summary>
public interface IReadRepository<T> where T : BaseEntity
{
    Task<IEnumerable<T>> GetAllAsync();
    Task<T?> GetByIdAsync(int id);
}
