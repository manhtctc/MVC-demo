using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Services;

/// <summary>
/// Áp dụng SRP &amp; DIP:
/// - SRP: Chỉ xử lý nghiệp vụ và kiểm tra tính hợp lệ của Sinh viên.
/// - DIP: Phụ thuộc vào abstraction IStudentRepository thay vì phụ thuộc trực tiếp vào DbContext hay StudentRepository.
/// </summary>
public class StudentService : IStudentService
{
    private readonly IStudentRepository _studentRepository;

    public StudentService(IStudentRepository studentRepository)
    {
        _studentRepository = studentRepository;
    }

    public Task<IEnumerable<Student>> GetAllStudentsAsync() =>
        _studentRepository.GetAllAsync();

    public Task<Student?> GetStudentByIdAsync(int id) =>
        _studentRepository.GetByIdAsync(id);

    public Task<Student?> GetStudentDetailsAsync(int id) =>
        _studentRepository.GetWithEnrollmentsAsync(id);

    public async Task<(bool Success, string? ErrorMessage)> CreateStudentAsync(Student student)
    {
        student.StudentCode = student.StudentCode.Trim().ToUpperInvariant();
        student.Email = student.Email.Trim();

        if (await _studentRepository.ExistsByCodeAsync(student.StudentCode))
        {
            return (false, $"Mã sinh viên '{student.StudentCode}' đã tồn tại.");
        }

        if (await _studentRepository.ExistsByEmailAsync(student.Email))
        {
            return (false, $"Email '{student.Email}' đã được sử dụng.");
        }

        if (student.DateOfBirth.Year < 1920 || student.DateOfBirth > DateTime.Today.AddYears(-15))
        {
            return (false, "Ngày sinh không hợp lệ (sinh viên phải từ 15 tuổi trở lên).");
        }

        student.DateOfBirth = DateTime.SpecifyKind(student.DateOfBirth, DateTimeKind.Utc);
        await _studentRepository.AddAsync(student);
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateStudentAsync(Student student)
    {
        student.StudentCode = student.StudentCode.Trim().ToUpperInvariant();
        student.Email = student.Email.Trim();

        if (await _studentRepository.ExistsByCodeAsync(student.StudentCode, student.Id))
        {
            return (false, $"Mã sinh viên '{student.StudentCode}' đã thuộc về sinh viên khác.");
        }

        if (await _studentRepository.ExistsByEmailAsync(student.Email, student.Id))
        {
            return (false, $"Email '{student.Email}' đã thuộc về sinh viên khác.");
        }

        if (student.DateOfBirth.Year < 1920 || student.DateOfBirth > DateTime.Today.AddYears(-15))
        {
            return (false, "Ngày sinh không hợp lệ (sinh viên phải từ 15 tuổi trở lên).");
        }

        student.DateOfBirth = DateTime.SpecifyKind(student.DateOfBirth, DateTimeKind.Utc);
        await _studentRepository.UpdateAsync(student);
        return (true, null);
    }

    public Task DeleteStudentAsync(int id) =>
        _studentRepository.DeleteAsync(id);
}
