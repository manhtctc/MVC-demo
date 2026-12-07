using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Repositories.Csv;

/// <summary>
/// [LSP & DIP] Tầng Repository lưu trữ trực tiếp xuống các file CSV (App_Data/csv/*.csv).
/// Thay thế hoàn toàn cho InMemory/EF Core Repository mà không cần sửa Service hay Controller.
/// </summary>
public class CsvStudentRepository : IStudentRepository
{
    private readonly CsvDataStore _store;

    public CsvStudentRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<Student>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            foreach (var s in _store.Students)
            {
                s.Enrollments = _store.Enrollments
                    .Where(e => e.StudentId == s.Id)
                    .Select(HydrateEnrollment)
                    .ToList();
            }
            return Task.FromResult<IEnumerable<Student>>(_store.Students.OrderBy(s => s.StudentCode).ToList());
        }
    }

    public Task<Student?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Students.FirstOrDefault(s => s.Id == id));
        }
    }

    public async Task<Student?> GetWithEnrollmentsAsync(int id)
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(s => s.Id == id);
    }

    public Task<bool> ExistsByCodeAsync(string studentCode, int? excludeId = null)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Students.Any(s =>
                s.StudentCode.Equals(studentCode, StringComparison.OrdinalIgnoreCase) &&
                (!excludeId.HasValue || s.Id != excludeId.Value)));
        }
    }

    public Task<bool> ExistsByEmailAsync(string email, int? excludeId = null)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Students.Any(s =>
                s.Email.Equals(email, StringComparison.OrdinalIgnoreCase) &&
                (!excludeId.HasValue || s.Id != excludeId.Value)));
        }
    }

    public Task AddAsync(Student entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Students.Add(entity);
            _store.SaveStudents();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Student entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Students.FirstOrDefault(s => s.Id == entity.Id);
            if (existing != null)
            {
                existing.StudentCode = entity.StudentCode;
                existing.FullName = entity.FullName;
                existing.Email = entity.Email;
                existing.PhoneNumber = entity.PhoneNumber;
                existing.DateOfBirth = entity.DateOfBirth;
                existing.Major = entity.Major;
                _store.SaveStudents();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            _store.Enrollments.RemoveAll(e => e.StudentId == id);
            _store.Students.RemoveAll(s => s.Id == id);
            _store.SaveEnrollments();
            _store.SaveStudents();
        }
        return Task.CompletedTask;
    }

    private Enrollment HydrateEnrollment(Enrollment e)
    {
        e.Course = _store.Courses.FirstOrDefault(c => c.Id == e.CourseId);
        if (e.Course != null)
        {
            e.Course.Instructor = _store.Instructors.FirstOrDefault(i => i.Id == e.Course.InstructorId);
        }
        return e;
    }
}

public class CsvInstructorRepository : IInstructorRepository
{
    private readonly CsvDataStore _store;

    public CsvInstructorRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<Instructor>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            foreach (var i in _store.Instructors)
            {
                i.Courses = _store.Courses
                    .Where(c => c.InstructorId == i.Id)
                    .Select(c =>
                    {
                        c.Enrollments = _store.Enrollments.Where(e => e.CourseId == c.Id).ToList();
                        return c;
                    })
                    .ToList();
            }
            return Task.FromResult<IEnumerable<Instructor>>(_store.Instructors.OrderBy(i => i.InstructorCode).ToList());
        }
    }

    public Task<Instructor?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Instructors.FirstOrDefault(i => i.Id == id));
        }
    }

    public async Task<Instructor?> GetWithCoursesAsync(int id)
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(i => i.Id == id);
    }

    public Task<bool> ExistsByCodeAsync(string instructorCode, int? excludeId = null)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Instructors.Any(i =>
                i.InstructorCode.Equals(instructorCode, StringComparison.OrdinalIgnoreCase) &&
                (!excludeId.HasValue || i.Id != excludeId.Value)));
        }
    }

    public Task<bool> ExistsByEmailAsync(string email, int? excludeId = null)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Instructors.Any(i =>
                i.Email.Equals(email, StringComparison.OrdinalIgnoreCase) &&
                (!excludeId.HasValue || i.Id != excludeId.Value)));
        }
    }

    public Task AddAsync(Instructor entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Instructors.Add(entity);
            _store.SaveInstructors();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Instructor entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Instructors.FirstOrDefault(i => i.Id == entity.Id);
            if (existing != null)
            {
                existing.InstructorCode = entity.InstructorCode;
                existing.FullName = entity.FullName;
                existing.Email = entity.Email;
                existing.PhoneNumber = entity.PhoneNumber;
                existing.Department = entity.Department;
                existing.AcademicTitle = entity.AcademicTitle;
                _store.SaveInstructors();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            foreach (var c in _store.Courses.Where(c => c.InstructorId == id))
            {
                c.InstructorId = null;
                c.Instructor = null;
            }
            _store.Instructors.RemoveAll(i => i.Id == id);
            _store.SaveCourses();
            _store.SaveInstructors();
        }
        return Task.CompletedTask;
    }
}

public class CsvCourseRepository : ICourseRepository
{
    private readonly CsvDataStore _store;

    public CsvCourseRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<Course>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            foreach (var c in _store.Courses)
            {
                c.Instructor = _store.Instructors.FirstOrDefault(i => i.Id == c.InstructorId);
                c.Enrollments = _store.Enrollments
                    .Where(e => e.CourseId == c.Id)
                    .Select(e =>
                    {
                        e.Student = _store.Students.FirstOrDefault(s => s.Id == e.StudentId);
                        return e;
                    })
                    .ToList();
            }
            return Task.FromResult<IEnumerable<Course>>(_store.Courses.OrderBy(c => c.CourseCode).ToList());
        }
    }

    public Task<Course?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Courses.FirstOrDefault(c => c.Id == id));
        }
    }

    public async Task<Course?> GetWithDetailsAsync(int id)
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(c => c.Id == id);
    }

    public Task<bool> ExistsByCodeAsync(string courseCode, int? excludeId = null)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Courses.Any(c =>
                c.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase) &&
                (!excludeId.HasValue || c.Id != excludeId.Value)));
        }
    }

    public Task AddAsync(Course entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Courses.Add(entity);
            _store.SaveCourses();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Course entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Courses.FirstOrDefault(c => c.Id == entity.Id);
            if (existing != null)
            {
                existing.CourseCode = entity.CourseCode;
                existing.Title = entity.Title;
                existing.Credits = entity.Credits;
                existing.Description = entity.Description;
                existing.InstructorId = entity.InstructorId;
                _store.SaveCourses();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            _store.Enrollments.RemoveAll(e => e.CourseId == id);
            _store.Courses.RemoveAll(c => c.Id == id);
            _store.SaveEnrollments();
            _store.SaveCourses();
        }
        return Task.CompletedTask;
    }
}

public class CsvEnrollmentRepository : IRepository<Enrollment>
{
    private readonly CsvDataStore _store;

    public CsvEnrollmentRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<Enrollment>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            foreach (var e in _store.Enrollments)
            {
                e.Student = _store.Students.FirstOrDefault(s => s.Id == e.StudentId);
                e.Course = _store.Courses.FirstOrDefault(c => c.Id == e.CourseId);
                if (e.Course != null)
                {
                    e.Course.Instructor = _store.Instructors.FirstOrDefault(i => i.Id == e.Course.InstructorId);
                }
            }
            return Task.FromResult<IEnumerable<Enrollment>>(_store.Enrollments.OrderByDescending(e => e.EnrollmentDate).ToList());
        }
    }

    public Task<Enrollment?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            var e = _store.Enrollments.FirstOrDefault(x => x.Id == id);
            if (e != null)
            {
                e.Student = _store.Students.FirstOrDefault(s => s.Id == e.StudentId);
                e.Course = _store.Courses.FirstOrDefault(c => c.Id == e.CourseId);
            }
            return Task.FromResult(e);
        }
    }

    public Task AddAsync(Enrollment entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Enrollments.Add(entity);
            _store.SaveEnrollments();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Enrollment entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Enrollments.FirstOrDefault(e => e.Id == entity.Id);
            if (existing != null)
            {
                existing.Grade = entity.Grade;
                existing.Status = entity.Status;
                _store.SaveEnrollments();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            _store.Enrollments.RemoveAll(e => e.Id == id);
            _store.SaveEnrollments();
        }
        return Task.CompletedTask;
    }
}

public class CsvUserRepository : IUserRepository
{
    private readonly CsvDataStore _store;

    public CsvUserRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<ApplicationUser>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult<IEnumerable<ApplicationUser>>(_store.Users.ToList());
        }
    }

    public Task<ApplicationUser?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Users.FirstOrDefault(u => u.Id == id));
        }
    }

    public Task<ApplicationUser?> GetByUsernameOrEmailAsync(string usernameOrEmail)
    {
        lock (_store.SyncLock)
        {
            var normalized = usernameOrEmail.Trim();
            var user = _store.Users.FirstOrDefault(u =>
                u.Username.Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            return Task.FromResult(user);
        }
    }

    public Task<bool> ExistsByUsernameAsync(string username)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Users.Any(u => u.Username.Equals(username.Trim(), StringComparison.OrdinalIgnoreCase)));
        }
    }

    public Task<bool> ExistsByEmailAsync(string email)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Users.Any(u => u.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase)));
        }
    }

    public Task AddAsync(ApplicationUser entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Users.Add(entity);
            _store.SaveUsers();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(ApplicationUser entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Users.FirstOrDefault(u => u.Id == entity.Id);
            if (existing != null)
            {
                existing.FullName = entity.FullName;
                existing.Email = entity.Email;
                existing.Role = entity.Role;
                existing.PasswordHash = entity.PasswordHash;
                _store.SaveUsers();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            _store.Users.RemoveAll(u => u.Id == id);
            _store.SaveUsers();
        }
        return Task.CompletedTask;
    }
}

public class CsvNotificationRepository : INotificationRepository
{
    private readonly CsvDataStore _store;

    public CsvNotificationRepository(CsvDataStore store)
    {
        _store = store;
    }

    public Task<IEnumerable<Notification>> GetAllAsync()
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult<IEnumerable<Notification>>(
                _store.Notifications.OrderByDescending(n => n.CreatedAt).ToList());
        }
    }

    public Task<Notification?> GetByIdAsync(int id)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Notifications.FirstOrDefault(n => n.Id == id));
        }
    }

    public Task<IEnumerable<Notification>> GetByRoleAsync(string role)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult<IEnumerable<Notification>>(
                _store.Notifications
                    .Where(n => n.TargetRole.Equals(role, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(n => n.CreatedAt)
                    .ToList());
        }
    }

    public Task<int> GetUnreadCountByRoleAsync(string role)
    {
        lock (_store.SyncLock)
        {
            return Task.FromResult(_store.Notifications.Count(n =>
                n.TargetRole.Equals(role, StringComparison.OrdinalIgnoreCase) && !n.IsRead));
        }
    }

    public Task MarkAsReadByEnrollmentIdAsync(int enrollmentId)
    {
        lock (_store.SyncLock)
        {
            bool changed = false;
            foreach (var n in _store.Notifications.Where(n => n.RelatedEnrollmentId == enrollmentId && !n.IsRead))
            {
                n.IsRead = true;
                changed = true;
            }
            if (changed) _store.SaveNotifications();
        }
        return Task.CompletedTask;
    }

    public Task AddAsync(Notification entity)
    {
        lock (_store.SyncLock)
        {
            entity.Id = _store.NextId();
            _store.Notifications.Add(entity);
            _store.SaveNotifications();
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Notification entity)
    {
        lock (_store.SyncLock)
        {
            var existing = _store.Notifications.FirstOrDefault(n => n.Id == entity.Id);
            if (existing != null)
            {
                existing.IsRead = entity.IsRead;
                _store.SaveNotifications();
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id)
    {
        lock (_store.SyncLock)
        {
            _store.Notifications.RemoveAll(n => n.Id == id);
            _store.SaveNotifications();
        }
        return Task.CompletedTask;
    }
}
