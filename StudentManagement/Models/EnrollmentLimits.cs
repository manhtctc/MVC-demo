namespace StudentManagement.Models;

public sealed record EnrollmentLimits(int ClassCapacity)
{
    public int RemainingSeats(Course course) => Math.Max(0,
        ClassCapacity - course.Enrollments.Count(e => e.Status == EnrollmentStatus.Approved));
}
