using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services.Interfaces;

namespace StudentManagement.Services;

/// <summary>
/// Áp dụng SRP &amp; DIP cho nghiệp vụ Đăng ký học phần, Phê duyệt đăng ký (Admin) và Cập nhật điểm.
/// </summary>
public class EnrollmentService : IEnrollmentService
{
    public const int MaxActiveCoursesForStudent = 5;

    private readonly IRepository<Enrollment> _enrollmentRepository;
    private readonly ICourseRepository _courseRepository;
    private readonly IStudentRepository _studentRepository;
    private readonly INotificationRepository _notificationRepository;

    private readonly EnrollmentWriter _writer;
    private readonly EnrollmentLimits _limits;

    public EnrollmentService(
        IRepository<Enrollment> enrollmentRepository,
        ICourseRepository courseRepository,
        IStudentRepository studentRepository,
        INotificationRepository notificationRepository,
        EnrollmentWriter writer, EnrollmentLimits limits)
    {
        _enrollmentRepository = enrollmentRepository;
        _courseRepository = courseRepository;
        _studentRepository = studentRepository;
        _notificationRepository = notificationRepository;
        _writer = writer;
        _limits = limits;
    }

    public Task<IEnumerable<Enrollment>> GetAllEnrollmentsAsync() =>
        _enrollmentRepository.GetAllAsync();

    public async Task<int> GetPendingCountAsync()
    {
        var all = await _enrollmentRepository.GetAllAsync();
        return all.Count(e => e.Status == EnrollmentStatus.Pending);
    }

    public Task<(bool Success, string? ErrorMessage, string Status)> EnrollStudentAsync(
        int studentId,
        int courseId,
        bool isStudentRequest = false) => _writer.RunAsync<(bool, string?, string)>(async () =>
    {
        var student = await _studentRepository.GetByIdAsync(studentId);
        if (student == null)
        {
            return (false, "Sinh viên không tồn tại.", string.Empty);
        }

        var course = await _courseRepository.GetWithDetailsAsync(courseId);
        if (course == null)
        {
            return (false, "Khóa học không tồn tại.", string.Empty);
        }

        var existing = course.Enrollments.FirstOrDefault(e => e.StudentId == studentId);
        if (existing?.Status == EnrollmentStatus.Approved)
            return (false, $"Sinh viên {student.FullName} đã đăng ký học phần này.", EnrollmentStatus.Approved);

        if (_limits.RemainingSeats(course) == 0)
            return (false, $"Lớp đã đủ {_limits.ClassCapacity} sinh viên.", string.Empty);

        if (isStudentRequest)
        {
            var studentWithEnrollments = await _studentRepository.GetWithEnrollmentsAsync(studentId);
            int activeCount = studentWithEnrollments?.Enrollments.Count(e =>
                e.CourseId != courseId && (e.Status == EnrollmentStatus.Pending || e.Status == EnrollmentStatus.Approved)) ?? 0;

            if (activeCount >= MaxActiveCoursesForStudent)
            {
                return (false, $"Hạn chế tài khoản Student: Mỗi sinh viên chỉ được đăng ký tối đa {MaxActiveCoursesForStudent} khóa học (bao gồm cả đang chờ duyệt).", string.Empty);
            }
        }

        var enrollment = existing ?? new Enrollment { StudentId = studentId, CourseId = courseId };
        enrollment.Status = EnrollmentStatus.Approved;
        enrollment.EnrollmentDate = DateTime.UtcNow;
        if (existing == null)
            await _enrollmentRepository.AddAsync(enrollment);
        else
        {
            await _enrollmentRepository.UpdateAsync(enrollment);
            await _notificationRepository.MarkAsReadByEnrollmentIdAsync(enrollment.Id);
        }
        return (true, (string?)null, EnrollmentStatus.Approved);
    });

    public Task<(bool Success, string? ErrorMessage)> ApproveEnrollmentAsync(int enrollmentId) => _writer.RunAsync<(bool, string?)>(async () =>
    {
        var enrollment = await _enrollmentRepository.GetByIdAsync(enrollmentId);
        if (enrollment == null)
        {
            return (false, "Không tìm thấy yêu cầu đăng ký khóa học.");
        }

        if (enrollment.Status == EnrollmentStatus.Approved)
            return (false, "Đăng ký đã được xác nhận.");
        var course = await _courseRepository.GetWithDetailsAsync(enrollment.CourseId);
        if (course == null || _limits.RemainingSeats(course) == 0)
            return (false, "Lớp không còn chỗ trống.");

        enrollment.Status = EnrollmentStatus.Approved;
        await _enrollmentRepository.UpdateAsync(enrollment);
        await _notificationRepository.MarkAsReadByEnrollmentIdAsync(enrollmentId);
        return (true, null);
    });

    public Task<(bool Success, string? ErrorMessage)> RejectEnrollmentAsync(int enrollmentId) => _writer.RunAsync<(bool, string?)>(async () =>
    {
        var enrollment = await _enrollmentRepository.GetByIdAsync(enrollmentId);
        if (enrollment == null)
        {
            return (false, "Không tìm thấy yêu cầu đăng ký khóa học.");
        }

        enrollment.Status = EnrollmentStatus.Rejected;
        await _enrollmentRepository.UpdateAsync(enrollment);
        await _notificationRepository.MarkAsReadByEnrollmentIdAsync(enrollmentId);
        return (true, null);
    });

    public Task<(bool Success, string? ErrorMessage)> UpdateGradeAsync(int enrollmentId, decimal? grade) => _writer.RunAsync<(bool, string?)>(async () =>
    {
        if (grade.HasValue && (grade.Value < 0 || grade.Value > 10))
        {
            return (false, "Điểm số phải nằm trong khoảng từ 0.0 đến 10.0.");
        }

        var enrollment = await _enrollmentRepository.GetByIdAsync(enrollmentId);
        if (enrollment == null)
        {
            return (false, "Không tìm thấy bản ghi đăng ký học phần.");
        }

        if (enrollment.Status != EnrollmentStatus.Approved)
        {
            return (false, "Chỉ được nhập điểm cho sinh viên đã được Admin xác nhận đăng ký khóa học.");
        }

        enrollment.Grade = grade;
        await _enrollmentRepository.UpdateAsync(enrollment);
        return (true, null);
    });

    public Task RemoveEnrollmentAsync(int enrollmentId) => _writer.RunAsync(async () =>
    {
        await _notificationRepository.MarkAsReadByEnrollmentIdAsync(enrollmentId);
        await _enrollmentRepository.DeleteAsync(enrollmentId);
        return true;
    });

}
