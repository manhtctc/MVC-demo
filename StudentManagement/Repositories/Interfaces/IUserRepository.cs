using StudentManagement.Models;

namespace StudentManagement.Repositories.Interfaces;

/// <summary>
/// [ISP & DIP] Giao diện truy xuất dữ liệu người dùng.
/// </summary>
public interface IUserRepository : IRepository<ApplicationUser>
{
    Task<ApplicationUser?> GetByUsernameOrEmailAsync(string usernameOrEmail);
    Task<bool> ExistsByUsernameAsync(string username);
    Task<bool> ExistsByEmailAsync(string email);
}
