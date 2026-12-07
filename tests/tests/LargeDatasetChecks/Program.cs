using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Builder;
using StudentManagement.Repositories.Csv;
using StudentManagement.Services.Auth;

if (args.Length > 1 || (args.Length == 1 && (!int.TryParse(args[0], out int n) || n < 1 || n > 500_000)))
{
    Console.Error.WriteLine("Usage: LargeDatasetChecks [1-500000]");
    return 2;
}
int count = args.Length == 0 ? 500_000 : int.Parse(args[0]);
var root = Directory.CreateTempSubdirectory("sims-benchmark-");
try
{
    Console.WriteLine("=== SIMS LARGE DATASET BENCHMARK ===");
    Console.WriteLine($"Requested student records: {count:N0}");
    Console.WriteLine("Data: synthetic students; no enrollments; isolated temporary directory");
    Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
    var csv = Path.Combine(root.FullName, "App_Data", "csv");
    Directory.CreateDirectory(csv);
    var path = Path.Combine(csv, "students.csv");
    using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
    {
        writer.WriteLine("Id,StudentCode,FullName,Email,PhoneNumber,DateOfBirth,Major,CreatedAt");
        for (int i = 1; i <= count; i++)
            writer.WriteLine($"{i},BENCH{i:D7},Test Student {i},student{i}@example.invalid,,2004-01-01T00:00:00.0000000Z,Computer Science,2026-01-01T00:00:00.0000000Z");
    }
    File.WriteAllText(Path.Combine(csv, "users.csv"), "Id,Username,Email,FullName,PasswordHash,Role,CreatedAt\n");
    Console.WriteLine($"CSV file size: {new FileInfo(path).Length / 1_000_000.0:F2} MB");
    var env = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root.FullName }).Environment;
    var timer = Stopwatch.StartNew();
    var store = new CsvDataStore(env, new Pbkdf2PasswordHasher());
    timer.Stop();
    double loadMs = timer.Elapsed.TotalMilliseconds;
    using var process = Process.GetCurrentProcess();
    process.Refresh();
    Console.WriteLine($"Loaded student records: {store.Students.Count:N0}");
    Console.WriteLine($"CSV load time: {loadMs:F2} ms");
    Console.WriteLine($"Working set after load: {process.WorkingSet64 / 1_000_000.0:F2} MB");
    var repo = new CsvStudentRepository(store);
    timer.Restart();
    var students = await repo.GetAllAsync();
    int returned = students.Count();
    timer.Stop();
    Console.WriteLine($"Repository records returned: {returned:N0}");
    Console.WriteLine($"Repository list processing time: {timer.Elapsed.TotalMilliseconds:F2} ms");
    timer.Restart();
    var last = await repo.GetByIdAsync(count);
    timer.Stop();
    Console.WriteLine($"Last-ID lookup time: {timer.Elapsed.TotalMilliseconds:F3} ms");
    process.Refresh();
    Console.WriteLine($"Peak process working set: {process.PeakWorkingSet64 / 1_000_000.0:F2} MB");
    bool passed = store.Students.Count == count && returned == count && last?.StudentCode == $"BENCH{count:D7}";
    Console.WriteLine(passed ? "DATA CHECK: PASS (row counts and last-ID lookup)" : "DATA CHECK: FAIL");
    Console.WriteLine("Peak includes benchmark overhead; not full-web or concurrent-user testing.");
    return passed ? 0 : 1;
}
finally
{
    root.Delete(recursive: true);
}
