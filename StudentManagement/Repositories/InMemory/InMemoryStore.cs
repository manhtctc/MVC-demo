using StudentManagement.Models;
using StudentManagement.Services.Auth;

namespace StudentManagement.Repositories.InMemory;

/// <summary>
/// Kho dữ liệu In-Memory có sẵn dữ liệu mẫu (Seed Data) để chạy demo ngay lập tức
/// khi chưa cấu hình PostgreSQL hoặc khi bật UseInMemoryStorage = true.
/// </summary>
public class InMemoryStore
{
    private readonly object _lock = new();
    private readonly IPasswordHasher _passwordHasher;
    public List<Student> Students { get; } = new();
    public List<Instructor> Instructors { get; } = new();
    public List<Course> Courses { get; } = new();
    public List<Enrollment> Enrollments { get; } = new();
    public List<ApplicationUser> Users { get; } = new();
    public List<Notification> Notifications { get; } = new();

    private int _nextId = 1;

    public InMemoryStore(IPasswordHasher passwordHasher)
    {
        _passwordHasher = passwordHasher;
        Seed();
    }

    public int NextId()
    {
        lock (_lock)
        {
            return _nextId++;
        }
    }

    private void Seed()
    {
        var inst1 = new Instructor
        {
            Id = NextId(),
            InstructorCode = "GV001",
            FullName = "Nguyễn Văn Đông",
            Email = "dong.nv@university.edu.vn",
            PhoneNumber = "0901234567",
            Department = "Công nghệ Phần mềm",
            AcademicTitle = "Tiến sĩ"
        };

        var inst2 = new Instructor
        {
            Id = NextId(),
            InstructorCode = "GV002",
            FullName = "Trần Thị Minh Châu",
            Email = "chau.ttm@university.edu.vn",
            PhoneNumber = "0912345678",
            Department = "Hệ thống Thông tin",
            AcademicTitle = "PGS.TS"
        };

        var inst3 = new Instructor
        {
            Id = NextId(),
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
            Id = NextId(),
            CourseCode = "SE101",
            Title = "Kiến trúc và Thiết kế Phần mềm (SOLID & Design Patterns)",
            Credits = 4,
            Description = "Áp dụng 5 nguyên lý SOLID, Clean Architecture và Design Patterns trong phát triển phần mềm.",
            InstructorId = inst1.Id
        };

        var course2 = new Course
        {
            Id = NextId(),
            CourseCode = "SE102",
            Title = "Lập trình Web với ASP.NET Core MVC",
            Credits = 3,
            Description = "Xây dựng ứng dụng Web theo mô hình MVC kết hợp Entity Framework Core và Dependency Injection.",
            InstructorId = inst1.Id
        };

        var course3 = new Course
        {
            Id = NextId(),
            CourseCode = "IS201",
            Title = "Hệ quản trị Cơ sở dữ liệu PostgreSQL",
            Credits = 3,
            Description = "Thiết kế, tối ưu hóa truy vấn và quản trị cơ sở dữ liệu quan hệ với PostgreSQL.",
            InstructorId = inst2.Id
        };

        Courses.AddRange(new[] { course1, course2, course3 });

        var stu1 = new Student
        {
            Id = NextId(),
            StudentCode = "SV001",
            FullName = "Lê Hoàng Nam",
            Email = "nam.lh@student.edu.vn",
            PhoneNumber = "0987654321",
            DateOfBirth = new DateTime(2004, 5, 15, 0, 0, 0, DateTimeKind.Utc),
            Major = "Kỹ thuật Phần mềm"
        };

        var stu2 = new Student
        {
            Id = NextId(),
            StudentCode = "SV002",
            FullName = "Phạm Ngọc Ánh",
            Email = "anh.pn@student.edu.vn",
            PhoneNumber = "0978123456",
            DateOfBirth = new DateTime(2004, 9, 20, 0, 0, 0, DateTimeKind.Utc),
            Major = "Hệ thống Thông tin"
        };

        var stu3 = new Student
        {
            Id = NextId(),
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
            new Enrollment { Id = NextId(), StudentId = stu1.Id, CourseId = course1.Id, Grade = 9.0m },
            new Enrollment { Id = NextId(), StudentId = stu1.Id, CourseId = course2.Id, Grade = 8.5m },
            new Enrollment { Id = NextId(), StudentId = stu2.Id, CourseId = course2.Id, Grade = 7.8m },
            new Enrollment { Id = NextId(), StudentId = stu3.Id, CourseId = course3.Id, Grade = 6.5m }
        });

        Users.AddRange(new[]
        {
            new ApplicationUser
            {
                Id = NextId(),
                Username = "admin",
                Email = "admin@gmail.com",
                FullName = "Quản trị viên Hệ thống",
                PasswordHash = _passwordHasher.HashPassword("123456"),
                Role = UserRoles.Admin
            },
            new ApplicationUser
            {
                Id = NextId(),
                Username = "instructor",
                Email = "dong.nv@university.edu.vn",
                FullName = "TS. Nguyễn Văn Đông",
                PasswordHash = _passwordHasher.HashPassword("Instructor@123"),
                Role = UserRoles.Instructor
            },
            new ApplicationUser
            {
                Id = NextId(),
                Username = "student",
                Email = "nam.lh@student.edu.vn",
                FullName = "Lê Hoàng Nam",
                PasswordHash = _passwordHasher.HashPassword("Student@123"),
                Role = UserRoles.Student
            }
        });
    }
}
