using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Services;

/// <summary>
/// Áp dụng SRP &amp; DIP cho nghiệp vụ quản lý Giảng viên.
/// </summary>
public class InstructorService : IInstructorService
{
    private readonly IInstructorRepository _instructorRepository;

    public InstructorService(IInstructorRepository instructorRepository)
    {
        _instructorRepository = instructorRepository;
    }

    public Task<IEnumerable<Instructor>> GetAllInstructorsAsync() =>
        _instructorRepository.GetAllAsync();

    public Task<Instructor?> GetInstructorByIdAsync(int id) =>
        _instructorRepository.GetByIdAsync(id);

    public Task<Instructor?> GetInstructorDetailsAsync(int id) =>
        _instructorRepository.GetWithCoursesAsync(id);

    public async Task<(bool Success, string? ErrorMessage)> CreateInstructorAsync(Instructor instructor)
    {
        instructor.InstructorCode = instructor.InstructorCode.Trim().ToUpperInvariant();
        instructor.Email = instructor.Email.Trim();

        if (await _instructorRepository.ExistsByCodeAsync(instructor.InstructorCode))
        {
            return (false, $"Mã giảng viên '{instructor.InstructorCode}' đã tồn tại.");
        }

        if (await _instructorRepository.ExistsByEmailAsync(instructor.Email))
        {
            return (false, $"Email '{instructor.Email}' đã được sử dụng.");
        }

        await _instructorRepository.AddAsync(instructor);
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateInstructorAsync(Instructor instructor)
    {
        instructor.InstructorCode = instructor.InstructorCode.Trim().ToUpperInvariant();
        instructor.Email = instructor.Email.Trim();

        if (await _instructorRepository.ExistsByCodeAsync(instructor.InstructorCode, instructor.Id))
        {
            return (false, $"Mã giảng viên '{instructor.InstructorCode}' đã thuộc về giảng viên khác.");
        }

        if (await _instructorRepository.ExistsByEmailAsync(instructor.Email, instructor.Id))
        {
            return (false, $"Email '{instructor.Email}' đã thuộc về giảng viên khác.");
        }

        await _instructorRepository.UpdateAsync(instructor);
        return (true, null);
    }

    public Task DeleteInstructorAsync(int id) =>
        _instructorRepository.DeleteAsync(id);
}
