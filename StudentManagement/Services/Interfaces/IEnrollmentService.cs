using StudentManagement.Models;

namespace StudentManagement.Services.Interfaces;

public interface IEnrollmentService
{
    Task<IEnumerable<Enrollment>> GetAllEnrollmentsAsync();
    Task<int> GetPendingCountAsync();
    Task<(bool Success, string? ErrorMessage, string Status)> EnrollStudentAsync(int studentId, int courseId, bool isStudentRequest = false);
    Task<(bool Success, string? ErrorMessage)> ApproveEnrollmentAsync(int enrollmentId);
    Task<(bool Success, string? ErrorMessage)> RejectEnrollmentAsync(int enrollmentId);
    Task<(bool Success, string? ErrorMessage)> UpdateGradeAsync(int enrollmentId, decimal? grade);
    Task RemoveEnrollmentAsync(int enrollmentId);
}
