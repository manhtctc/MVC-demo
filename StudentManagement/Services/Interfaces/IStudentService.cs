using StudentManagement.Models;

namespace StudentManagement.Services.Interfaces;

public interface IStudentService
{
    Task<IEnumerable<Student>> GetAllStudentsAsync();
    Task<Student?> GetStudentByIdAsync(int id);
    Task<Student?> GetStudentDetailsAsync(int id);
    Task<(bool Success, string? ErrorMessage)> CreateStudentAsync(Student student);
    Task<(bool Success, string? ErrorMessage)> UpdateStudentAsync(Student student);
    Task DeleteStudentAsync(int id);
}
