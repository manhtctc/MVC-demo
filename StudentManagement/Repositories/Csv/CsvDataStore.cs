using System.Globalization;
using StudentManagement.Models;
using StudentManagement.Services.Auth;

namespace StudentManagement.Repositories.Csv;

/// <summary>
/// [SRP] Quản lý đọc/ghi và đồng bộ dữ liệu ra các file CSV trong thư mục App_Data/csv.
/// Tự động nạp dữ liệu từ CSV khi khởi động và lưu xuống file ngay sau mỗi thao tác Thêm/Sửa/Xóa.
/// </summary>
public class CsvDataStore
{
    public object SyncLock { get; } = new();
    private readonly IPasswordHasher _passwordHasher;

    public string CsvDirectory { get; }
    private string StudentsPath => Path.Combine(CsvDirectory, "students.csv");
    private string InstructorsPath => Path.Combine(CsvDirectory, "instructors.csv");
    private string CoursesPath => Path.Combine(CsvDirectory, "courses.csv");
    private string EnrollmentsPath => Path.Combine(CsvDirectory, "enrollments.csv");
    private string UsersPath => Path.Combine(CsvDirectory, "users.csv");
    private string NotificationsPath => Path.Combine(CsvDirectory, "notifications.csv");

    public List<Student> Students { get; } = new();
    public List<Instructor> Instructors { get; } = new();
    public List<Course> Courses { get; } = new();
    public List<Enrollment> Enrollments { get; } = new();
    public List<ApplicationUser> Users { get; } = new();
    public List<Notification> Notifications { get; } = new();

    private int _nextId = 1;

    public CsvDataStore(IWebHostEnvironment env, IPasswordHasher passwordHasher)
    {
        _passwordHasher = passwordHasher;
        CsvDirectory = Path.Combine(env.ContentRootPath, "App_Data", "csv");
        Directory.CreateDirectory(CsvDirectory);

        LoadOrSeedAll();
    }

    public int NextId()
    {
        lock (SyncLock)
        {
            return _nextId++;
        }
    }

    private void LoadOrSeedAll()
    {
        lock (SyncLock)
        {
            bool anyFileExists = File.Exists(StudentsPath)
                || File.Exists(InstructorsPath)
                || File.Exists(CoursesPath)
                || File.Exists(EnrollmentsPath)
                || File.Exists(UsersPath);

            if (!anyFileExists)
            {
                SeedInitialData();
                SaveAll();
                return;
            }

            LoadInstructors();
            LoadCourses();
            LoadStudents();
            LoadEnrollments();
            LoadUsers();
            LoadNotifications();

            // Đảm bảo luôn có tài khoản Admin mặc định nếu file users.csv chưa tồn tại
            if (!File.Exists(UsersPath))
            {
                SeedDefaultUsers();
                SaveUsers();
            }

            int maxId = new[]
            {
                Students.Select(x => x.Id).DefaultIfEmpty(0).Max(),
                Instructors.Select(x => x.Id).DefaultIfEmpty(0).Max(),
                Courses.Select(x => x.Id).DefaultIfEmpty(0).Max(),
                Enrollments.Select(x => x.Id).DefaultIfEmpty(0).Max(),
                Users.Select(x => x.Id).DefaultIfEmpty(0).Max(),
                Notifications.Select(x => x.Id).DefaultIfEmpty(0).Max()
            }.Max();

            _nextId = maxId + 1;
        }
    }

    private void LoadInstructors()
    {
        Instructors.Clear();
        foreach (var r in CsvHelper.ReadAllRows(InstructorsPath))
        {
            if (r.Length < 8) continue;
            Instructors.Add(new Instructor
            {
                Id = int.Parse(r[0]),
                InstructorCode = r[1],
                FullName = r[2],
                Email = r[3],
                PhoneNumber = string.IsNullOrEmpty(r[4]) ? null : r[4],
                Department = r[5],
                AcademicTitle = r[6],
                CreatedAt = DateTime.Parse(r[7], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void LoadCourses()
    {
        Courses.Clear();
        foreach (var r in CsvHelper.ReadAllRows(CoursesPath))
        {
            if (r.Length < 7) continue;
            Courses.Add(new Course
            {
                Id = int.Parse(r[0]),
                CourseCode = r[1],
                Title = r[2],
                Credits = int.Parse(r[3]),
                Description = string.IsNullOrEmpty(r[4]) ? null : r[4],
                InstructorId = string.IsNullOrEmpty(r[5]) ? null : int.Parse(r[5]),
                CreatedAt = DateTime.Parse(r[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void LoadStudents()
    {
        Students.Clear();
        foreach (var r in CsvHelper.ReadAllRows(StudentsPath))
        {
            if (r.Length < 8) continue;
            Students.Add(new Student
            {
                Id = int.Parse(r[0]),
                StudentCode = r[1],
                FullName = r[2],
                Email = r[3],
                PhoneNumber = string.IsNullOrEmpty(r[4]) ? null : r[4],
                DateOfBirth = DateTime.Parse(r[5], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Major = r[6],
                CreatedAt = DateTime.Parse(r[7], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void LoadEnrollments()
    {
        Enrollments.Clear();
        foreach (var r in CsvHelper.ReadAllRows(EnrollmentsPath))
        {
            if (r.Length < 6) continue;
            Enrollments.Add(new Enrollment
            {
                Id = int.Parse(r[0]),
                StudentId = int.Parse(r[1]),
                CourseId = int.Parse(r[2]),
                EnrollmentDate = DateTime.Parse(r[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Grade = string.IsNullOrEmpty(r[4]) ? null : decimal.Parse(r[4], CultureInfo.InvariantCulture),
                CreatedAt = DateTime.Parse(r[5], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Status = r.Length >= 7 && !string.IsNullOrEmpty(r[6]) ? r[6] : EnrollmentStatus.Approved
            });
        }
    }

    private void LoadNotifications()
    {
        Notifications.Clear();
        foreach (var r in CsvHelper.ReadAllRows(NotificationsPath))
        {
            if (r.Length < 7) continue;
            Notifications.Add(new Notification
            {
                Id = int.Parse(r[0]),
                Title = r[1],
                Message = r[2],
                TargetRole = r[3],
                RelatedEnrollmentId = string.IsNullOrEmpty(r[4]) ? null : int.Parse(r[4]),
                IsRead = bool.Parse(r[5]),
                CreatedAt = DateTime.Parse(r[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    private void LoadUsers()
    {
        Users.Clear();
        foreach (var r in CsvHelper.ReadAllRows(UsersPath))
        {
            if (r.Length < 7) continue;
            Users.Add(new ApplicationUser
            {
                Id = int.Parse(r[0]),
                Username = r[1],
                Email = r[2],
                FullName = r[3],
                PasswordHash = r[4],
                Role = r[5],
                CreatedAt = DateTime.Parse(r[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            });
        }
    }

    public void SaveStudents()
    {
        CsvHelper.WriteAllRows(
            StudentsPath,
            new[] { "Id", "StudentCode", "FullName", "Email", "PhoneNumber", "DateOfBirth", "Major", "CreatedAt" },
            Students.Select(s => new[]
            {
                s.Id.ToString(),
                s.StudentCode,
                s.FullName,
                s.Email,
                s.PhoneNumber ?? string.Empty,
                s.DateOfBirth.ToString("O", CultureInfo.InvariantCulture),
                s.Major,
                s.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
            }));
    }

    public void SaveInstructors()
    {
        CsvHelper.WriteAllRows(
            InstructorsPath,
            new[] { "Id", "InstructorCode", "FullName", "Email", "PhoneNumber", "Department", "AcademicTitle", "CreatedAt" },
            Instructors.Select(i => new[]
            {
                i.Id.ToString(),
                i.InstructorCode,
                i.FullName,
                i.Email,
                i.PhoneNumber ?? string.Empty,
                i.Department,
                i.AcademicTitle,
                i.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
            }));
    }

    public void SaveCourses()
    {
        CsvHelper.WriteAllRows(
            CoursesPath,
            new[] { "Id", "CourseCode", "Title", "Credits", "Description", "InstructorId", "CreatedAt" },
            Courses.Select(c => new[]
            {
                c.Id.ToString(),
                c.CourseCode,
                c.Title,
                c.Credits.ToString(),
                c.Description ?? string.Empty,
                c.InstructorId?.ToString() ?? string.Empty,
                c.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
            }));
    }

    public void SaveEnrollments()
    {
        CsvHelper.WriteAllRows(
            EnrollmentsPath,
            new[] { "Id", "StudentId", "CourseId", "EnrollmentDate", "Grade", "CreatedAt", "Status" },
            Enrollments.Select(e => new[]
            {
                e.Id.ToString(),
                e.StudentId.ToString(),
                e.CourseId.ToString(),
                e.EnrollmentDate.ToString("O", CultureInfo.InvariantCulture),
                e.Grade?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                e.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
                e.Status
            }));
    }

    public void SaveNotifications()
    {
        CsvHelper.WriteAllRows(
            NotificationsPath,
            new[] { "Id", "Title", "Message", "TargetRole", "RelatedEnrollmentId", "IsRead", "CreatedAt" },
            Notifications.Select(n => new[]
            {
                n.Id.ToString(),
                n.Title,
                n.Message,
                n.TargetRole,
                n.RelatedEnrollmentId?.ToString() ?? string.Empty,
                n.IsRead.ToString(),
                n.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
            }));
    }

    public void SaveUsers()
    {
        CsvHelper.WriteAllRows(
            UsersPath,
            new[] { "Id", "Username", "Email", "FullName", "PasswordHash", "Role", "CreatedAt" },
            Users.Select(u => new[]
            {
                u.Id.ToString(),
                u.Username,
                u.Email,
                u.FullName,
                u.PasswordHash,
                u.Role,
                u.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
            }));
    }

    private void SaveAll()
    {
        SaveInstructors();
        SaveCourses();
        SaveStudents();
        SaveEnrollments();
        SaveUsers();
        SaveNotifications();
    }

    private void SeedInitialData()
    {
        var inst1 = new Instructor
        {
            Id = _nextId++,
            InstructorCode = "GV001",
            FullName = "Nguyễn Văn Đông",
            Email = "dong.nv@university.edu.vn",
            PhoneNumber = "0901234567",
            Department = "Công nghệ Phần mềm",
            AcademicTitle = "Tiến sĩ"
        };

        var inst2 = new Instructor
        {
            Id = _nextId++,
            InstructorCode = "GV002",
            FullName = "Trần Thị Minh Châu",
            Email = "chau.ttm@university.edu.vn",
            PhoneNumber = "0912345678",
            Department = "Hệ thống Thông tin",
            AcademicTitle = "PGS.TS"
        };

        var inst3 = new Instructor
        {
            Id = _nextId++,
            InstructorCode = "GV003",
            FullName = "Phạm Quốc Hùng",
            Email = "hung.pq@university.edu.vn",
            PhoneNumber = "0933445566",
            Department = "Khoa học Máy tính",
            AcademicTitle = "Thạc sĩ"
        };

        Instructors.AddRange(new[] { inst1, inst2, inst3 });

        var course1 = new Course
        {
            Id = _nextId++,
            CourseCode = "SE101",
            Title = "Kiến trúc và Thiết kế Phần mềm (SOLID & Design Patterns)",
            Credits = 4,
            Description = "Áp dụng 5 nguyên lý SOLID, Clean Architecture và Design Patterns trong phát triển phần mềm.",
            InstructorId = inst1.Id
        };

        var course2 = new Course
        {
            Id = _nextId++,
            CourseCode = "SE102",
            Title = "Lập trình Web với ASP.NET Core MVC",
            Credits = 3,
            Description = "Xây dựng ứng dụng Web theo mô hình MVC kết hợp Entity Framework Core và Dependency Injection.",
            InstructorId = inst1.Id
        };

        var course3 = new Course
        {
            Id = _nextId++,
            CourseCode = "IS201",
            Title = "Hệ quản trị Cơ sở dữ liệu PostgreSQL",
            Credits = 3,
            Description = "Thiết kế, tối ưu hóa truy vấn và quản trị cơ sở dữ liệu quan hệ với PostgreSQL.",
            InstructorId = inst2.Id
        };

        Courses.AddRange(new[] { course1, course2, course3 });

        var stu1 = new Student
        {
            Id = _nextId++,
            StudentCode = "SV001",
            FullName = "Lê Hoàng Nam",
            Email = "nam.lh@student.edu.vn",
            PhoneNumber = "0987654321",
            DateOfBirth = new DateTime(2004, 5, 15, 0, 0, 0, DateTimeKind.Utc),
            Major = "Kỹ thuật Phần mềm"
        };

        var stu2 = new Student
        {
            Id = _nextId++,
            StudentCode = "SV002",
            FullName = "Phạm Ngọc Ánh",
            Email = "anh.pn@student.edu.vn",
            PhoneNumber = "0978123456",
            DateOfBirth = new DateTime(2004, 9, 20, 0, 0, 0, DateTimeKind.Utc),
            Major = "Hệ thống Thông tin"
        };

        var stu3 = new Student
        {
            Id = _nextId++,
            StudentCode = "SV003",
            FullName = "Đỗ Minh Tuấn",
            Email = "tuan.dm@student.edu.vn",
            PhoneNumber = "0965432109",
            DateOfBirth = new DateTime(2005, 2, 10, 0, 0, 0, DateTimeKind.Utc),
            Major = "Khoa học Máy tính"
        };

        Students.AddRange(new[] { stu1, stu2, stu3 });

        Enrollments.AddRange(new[]
        {
            new Enrollment { Id = _nextId++, StudentId = stu1.Id, CourseId = course1.Id, Grade = 9.0m },
            new Enrollment { Id = _nextId++, StudentId = stu1.Id, CourseId = course2.Id, Grade = 8.5m },
            new Enrollment { Id = _nextId++, StudentId = stu2.Id, CourseId = course2.Id, Grade = 7.8m },
            new Enrollment { Id = _nextId++, StudentId = stu3.Id, CourseId = course3.Id, Grade = 6.5m }
        });

        SeedDefaultUsers();
    }

    private void SeedDefaultUsers()
    {
        Users.AddRange(new[]
        {
            new ApplicationUser
            {
                Id = _nextId++,
                Username = "admin",
                Email = "admin@gmail.com",
                FullName = "Quản trị viên Hệ thống",
                PasswordHash = _passwordHasher.HashPassword("123456"),
                Role = UserRoles.Admin
            },
            new ApplicationUser
            {
                Id = _nextId++,
                Username = "instructor",
                Email = "dong.nv@university.edu.vn",
                FullName = "TS. Nguyễn Văn Đông",
                PasswordHash = _passwordHasher.HashPassword("Instructor@123"),
                Role = UserRoles.Instructor
            },
            new ApplicationUser
            {
                Id = _nextId++,
                Username = "student",
                Email = "nam.lh@student.edu.vn",
                FullName = "Lê Hoàng Nam",
                PasswordHash = _passwordHasher.HashPassword("Student@123"),
                Role = UserRoles.Student
            }
        });
    }
}
