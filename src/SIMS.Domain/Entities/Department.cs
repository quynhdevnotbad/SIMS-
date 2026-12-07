// SIMS.Domain/Entities/Department.cs
// Demonstrates Aggregation: Department aggregates Course instances (shared ownership, independent lifecycle).

namespace SIMS.Domain.Entities;

public class Department
{
    private readonly List<Course> _courses = new();

    public string DepartmentId { get; private set; }
    public string Name { get; private set; }
    public IReadOnlyCollection<Course> Courses => _courses.AsReadOnly();

    public Department(string departmentId, string name)
    {
        if (string.IsNullOrWhiteSpace(departmentId))
            throw new ArgumentException("Department ID cannot be empty.", nameof(departmentId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Department name cannot be empty.", nameof(name));

        DepartmentId = departmentId.Trim().ToUpperInvariant();
        Name = name.Trim();
    }

    public void AddCourse(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);
        if (!_courses.Any(c => c.CourseCode == course.CourseCode))
        {
            _courses.Add(course);
        }
    }
}
