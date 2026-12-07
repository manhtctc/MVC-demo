using Microsoft.EntityFrameworkCore;
using StudentManagement.Models;
using StudentManagement.Services.Auth;

namespace StudentManagement.Data;

/// <summary>
/// Khởi tạo cấu trúc bảng và dữ liệu mẫu ban đầu cho PostgreSQL.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider serviceProvider, ILogger logger)
    {
        try
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            await context.Database.EnsureCreatedAsync();

            if (await context.Instructors.AnyAsync() || await context.Students.AnyAsync() || await context.Courses.AnyAsync())
            {
                return;
            }

            var instructors = new List<Instructor>
            {
                new()
                {
                    InstructorCode = "GV001",
                    FullName = "TS. Nguyễn Văn Đông",
                    Email = "dong.nv@university.edu.vn",
                    PhoneNumber = "0901234567",
                    Department = "Công nghệ Phần mềm",
                    AcademicTitle = "Tiến sĩ"
                },
                new()
                {
                    InstructorCode = "GV002",
                    FullName = "ThS. Trần Thị Minh Châu",
                    Email = "chau.ttm@university.edu.vn",
                    PhoneNumber = "0912345678",
                    Department = "Hệ thống Thông tin",
                    AcademicTitle = "Thạc sĩ"
                }
            };
            await context.Instructors.AddRangeAsync(instructors);
            await context.SaveChangesAsync();

            var courses = new List<Course>
            {
                new()
                {
                    CourseCode = "SE101",
                    Title = "Kiến trúc và Thiết kế Phần mềm (SOLID & Design Patterns)",
                    Credits = 4,
                    Description = "Áp dụng các nguyên lý SOLID, Clean Architecture và Design Patterns trong phát triển phần mềm.",
                    InstructorId = instructors[0].Id
                },
                new()
                {
                    CourseCode = "SE102",
                    Title = "Lập trình Web với ASP.NET Core MVC",
                    Credits = 3,
                    Description = "Xây dựng ứng dụng Web theo mô hình MVC kết hợp Entity Framework Core và PostgreSQL.",
                    InstructorId = instructors[0].Id
                },
                new()
                {
                    CourseCode = "IS201",
                    Title = "Hệ quản trị Cơ sở dữ liệu PostgreSQL",
                    Credits = 3,
                    Description = "Thiết kế, tối ưu hóa truy vấn và quản trị cơ sở dữ liệu quan hệ với PostgreSQL.",
                    InstructorId = instructors[1].Id
                }
            };
            await context.Courses.AddRangeAsync(courses);
            await context.SaveChangesAsync();

            var students = new List<Student>
            {
                new()
                {
                    StudentCode = "SV001",
                    FullName = "Lê Hoàng Nam",
                    Email = "nam.lh@student.edu.vn",
                    PhoneNumber = "0987654321",
                    DateOfBirth = new DateTime(2004, 5, 15, 0, 0, 0, DateTimeKind.Utc),
                    Major = "Kỹ thuật Phần mềm"
                },
                new()
                {
                    StudentCode = "SV002",
                    FullName = "Phạm Ngọc Ánh",
                    Email = "anh.pn@student.edu.vn",
                    PhoneNumber = "0978123456",
                    DateOfBirth = new DateTime(2004, 9, 20, 0, 0, 0, DateTimeKind.Utc),
                    Major = "Hệ thống Thông tin"
                },
                new()
                {
                    StudentCode = "SV003",
                    FullName = "Đỗ Minh Tuấn",
                    Email = "tuan.dm@student.edu.vn",
                    PhoneNumber = "0965432109",
                    DateOfBirth = new DateTime(2005, 2, 10, 0, 0, 0, DateTimeKind.Utc),
                    Major = "Khoa học Máy tính"
                }
            };
            await context.Students.AddRangeAsync(students);
            await context.SaveChangesAsync();

            var enrollments = new List<Enrollment>
            {
                new() { StudentId = students[0].Id, CourseId = courses[0].Id, Grade = 9.0m },
                new() { StudentId = students[0].Id, CourseId = courses[1].Id, Grade = 8.5m },
                new() { StudentId = students[1].Id, CourseId = courses[1].Id, Grade = 7.8m },
                new() { StudentId = students[2].Id, CourseId = courses[2].Id, Grade = 6.5m }
            };
            await context.Enrollments.AddRangeAsync(enrollments);

            if (!await context.Users.AnyAsync())
            {
                var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
                var users = new List<ApplicationUser>
                {
                    new()
                    {
                        Username = "admin",
                        Email = "admin@gmail.com",
                        FullName = "Quản trị viên Hệ thống",
                        PasswordHash = hasher.HashPassword("123456"),
                        Role = UserRoles.Admin
                    },
                    new()
                    {
                        Username = "instructor",
                        Email = "dong.nv@university.edu.vn",
                        FullName = "TS. Nguyễn Văn Đông",
                        PasswordHash = hasher.HashPassword("Instructor@123"),
                        Role = UserRoles.Instructor
                    },
                    new()
                    {
                        Username = "student",
                        Email = "nam.lh@student.edu.vn",
                        FullName = "Lê Hoàng Nam",
                        PasswordHash = hasher.HashPassword("Student@123"),
                        Role = UserRoles.Student
                    }
                };
                await context.Users.AddRangeAsync(users);
            }

            await context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể tự động khởi tạo dữ liệu ban đầu với PostgreSQL. Vui lòng kiểm tra container Docker và mật khẩu trong appsettings.json.");
        }
    }
}
