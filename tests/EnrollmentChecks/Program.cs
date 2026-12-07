using Microsoft.AspNetCore.Builder;
using StudentManagement.Models;
using StudentManagement.Repositories.Csv;
using StudentManagement.Services;
using StudentManagement.Services.Auth;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var root = Directory.CreateTempSubdirectory("enrollment-check-");
try
{
    var env = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root.FullName }).Environment;
    var hasher = new Pbkdf2PasswordHasher();
    var store = new CsvDataStore(env, hasher);
    var writer = new EnrollmentWriter();
    var limits = new EnrollmentLimits(2);
    EnrollmentService Request() => new(new CsvEnrollmentRepository(store), new CsvCourseRepository(store),
        new CsvStudentRepository(store), new CsvNotificationRepository(store), writer, limits);
    var students = Enumerable.Range(1, 3).Select(i => new Student { StudentCode = $"TEST{i}" }).ToArray();
    foreach (var student in students) await new CsvStudentRepository(store).AddAsync(student);
    var courses = new CsvCourseRepository(store);
    for (int round = 0; round < 30; round++)
    {
        var course = new Course { CourseCode = $"TEST{round}" };
        await courses.AddAsync(course);
        var first = await Request().EnrollStudentAsync(students[0].Id, course.Id, true);
        Check(first.Success && first.Status == EnrollmentStatus.Approved, "First registration must auto-approve");
        using var start = new Barrier(2);
        var results = await Task.WhenAll(students.Skip(1).Select(student => Task.Run(async () =>
        {
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return await Request().EnrollStudentAsync(student.Id, course.Id, true);
        })));
        Check(results.Count(r => r.Success && r.Status == EnrollmentStatus.Approved) == 1, "Exactly one winner");
        Check(results.Count(r => !r.Success && r.ErrorMessage!.Contains("đã đủ")) == 1, "Other student must see class full");
        var reloaded = new CsvDataStore(env, hasher);
        var rows = reloaded.Enrollments.Where(e => e.CourseId == course.Id).ToList();
        Check(rows.Count == 2 && rows.All(e => e.Status == EnrollmentStatus.Approved)
            && rows.Select(e => e.StudentId).Distinct().Count() == 2, "CSV must contain exactly two approved students");
        var repeat = await Request().EnrollStudentAsync(rows[1].StudentId, course.Id, true);
        Check(!repeat.Success, "Duplicate enrollment");
        var loser = students.Single(s => rows.All(e => e.StudentId != s.Id));
        var legacy = new Enrollment { CourseId = course.Id, StudentId = loser.Id, Status = EnrollmentStatus.Pending };
        await new CsvEnrollmentRepository(store).AddAsync(legacy);
        Check(!(await Request().ApproveEnrollmentAsync(legacy.Id)).Success, "Manual approval cannot overbook");
        await Request().RemoveEnrollmentAsync(rows[0].Id);
        Check((await Request().ApproveEnrollmentAsync(legacy.Id)).Success, "Released seat must be available");
        foreach (var row in store.Enrollments.Where(e => e.CourseId == course.Id).ToList())
            await Request().RemoveEnrollmentAsync(row.Id);
    }
    for (int i = 0; i < 6; i++)
    {
        var course = new Course { CourseCode = $"LIMIT{i}" };
        await courses.AddAsync(course);
        var result = await Request().EnrollStudentAsync(students[0].Id, course.Id, true);
        Check(result.Success == (i < 5), "Student five-course limit");
    }
    Console.WriteLine("PASS: 30 final-seat races, CSV reload, automatic approval, duplicates, legacy approvals, released seats and student limit.");
}
finally
{
    root.Delete(recursive: true);
}
