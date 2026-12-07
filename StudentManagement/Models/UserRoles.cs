namespace StudentManagement.Models;

/// <summary>
/// Định nghĩa các vai trò phân quyền trong hệ thống.
/// </summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Instructor = "Instructor";
    public const string Student = "Student";

    public static readonly IReadOnlyList<string> All = new[] { Admin, Instructor, Student };
}
