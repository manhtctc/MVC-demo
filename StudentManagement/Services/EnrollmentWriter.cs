using Microsoft.EntityFrameworkCore;
using StudentManagement.Data;

namespace StudentManagement.Services;

public sealed class EnrollmentWriter(ApplicationDbContext? database = null)
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> write)
    {
        if (database is not null)
        {
            await using var transaction = await database.Database.BeginTransactionAsync();
            await database.Database.ExecuteSqlRawAsync("""LOCK TABLE "Enrollments" IN SHARE ROW EXCLUSIVE MODE""");
            var result = await write();
            await transaction.CommitAsync();
            return result;
        }

        await gate.WaitAsync();
        try { return await write(); }
        finally { gate.Release(); }
    }
}
