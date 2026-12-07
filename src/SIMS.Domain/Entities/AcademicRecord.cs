// SIMS.Domain/Entities/AcademicRecord.cs
// Demonstrates Composition: AcademicRecord lifecycle is bound strictly to the owning Student.

namespace SIMS.Domain.Entities;

public class AcademicRecord
{
    public string CourseCode { get; private set; }
    public double Grade { get; private set; }
    public int Credits { get; private set; }
    public string Semester { get; private set; }

    public AcademicRecord(string courseCode, double grade, int credits, string semester)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            throw new ArgumentException("Course code cannot be empty.", nameof(courseCode));
        if (grade < 0.0 || grade > 4.0)
            throw new ArgumentOutOfRangeException(nameof(grade), "Grade must be between 0.0 and 4.0.");
        if (credits < 1)
            throw new ArgumentOutOfRangeException(nameof(credits), "Credits must be positive.");

        CourseCode = courseCode.Trim().ToUpperInvariant();
        Grade = grade;
        Credits = credits;
        Semester = semester?.Trim() ?? "Fall 2026";
    }
}
