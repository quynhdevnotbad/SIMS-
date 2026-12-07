// SIMS.Domain/Entities/Course.cs
namespace SIMS.Domain.Entities;

public class Course
{
    public string CourseCode { get; private set; }
    public string Title { get; private set; }
    public int Credits { get; private set; }
    public string DepartmentId { get; private set; }
    public int MaxCapacity { get; private set; }
    public int CurrentEnrollment { get; private set; }

    public Course(string courseCode, string title, int credits, string departmentId, int maxCapacity)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            throw new ArgumentException("Course code is required.", nameof(courseCode));
        if (credits < 1 || credits > 12)
            throw new ArgumentOutOfRangeException(nameof(credits), "Credits must be between 1 and 12.");
        if (maxCapacity < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCapacity), "Capacity must be at least 1.");

        CourseCode = courseCode.Trim().ToUpperInvariant();
        Title = title?.Trim() ?? throw new ArgumentNullException(nameof(title));
        Credits = credits;
        DepartmentId = departmentId?.Trim().ToUpperInvariant() ?? throw new ArgumentNullException(nameof(departmentId));
        MaxCapacity = maxCapacity;
        CurrentEnrollment = 0;
    }

    public bool HasCapacity => CurrentEnrollment < MaxCapacity;

    public void IncrementEnrollment()
    {
        if (!HasCapacity)
            throw new InvalidOperationException($"Course {CourseCode} is at full capacity.");
        CurrentEnrollment++;
    }
}
