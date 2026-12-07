// SIMS.Domain/Entities/Enrollment.cs
namespace SIMS.Domain.Entities;

public class Enrollment
{
    public string StudentId { get; private set; }
    public string CourseCode { get; private set; }
    public DateTime EnrolledAt { get; private set; }
    public string Status { get; private set; }

    public Enrollment(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            throw new ArgumentException("Student ID is required.", nameof(studentId));
        if (string.IsNullOrWhiteSpace(courseCode))
            throw new ArgumentException("Course code is required.", nameof(courseCode));

        StudentId = studentId.Trim().ToUpperInvariant();
        CourseCode = courseCode.Trim().ToUpperInvariant();
        EnrolledAt = DateTime.UtcNow;
        Status = "Enrolled";
    }
}
