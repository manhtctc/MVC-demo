using StudentManagement.Models;

namespace StudentManagement.Services.Interfaces;

public interface IInstructorService
{
    Task<IEnumerable<Instructor>> GetAllInstructorsAsync();
    Task<Instructor?> GetInstructorByIdAsync(int id);
    Task<Instructor?> GetInstructorDetailsAsync(int id);
    Task<(bool Success, string? ErrorMessage)> CreateInstructorAsync(Instructor instructor);
    Task<(bool Success, string? ErrorMessage)> UpdateInstructorAsync(Instructor instructor);
    Task DeleteInstructorAsync(int id);
}
