// SIMS.Infrastructure/Persistence/Ef/Records.cs
// EF Core persistence models mapping cleanly to SIMS.Domain entities without mutating Domain or Application.

namespace SIMS.Infrastructure.Persistence.Ef;

public class DepartmentRecord
{
    public string DepartmentId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class StudentRecord
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public double Gpa { get; set; }
    public string DepartmentId { get; set; } = "DEP-CS";
    public DateTime EnrollmentDate { get; set; }

    public ICollection<EnrollmentRecord> Enrollments { get; set; } = new List<EnrollmentRecord>();
    public ICollection<GradeRecord> Grades { get; set; } = new List<GradeRecord>();
}

public class TeacherRecord
{
    public int Id { get; set; }
    public string TeacherId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DepartmentId { get; set; } = "DEP-CS";
    public DateTime HireDate { get; set; } = DateTime.UtcNow;

    public ICollection<CourseRecord> Courses { get; set; } = new List<CourseRecord>();
}

public class CourseRecord
{
    public string CourseCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Credits { get; set; }
    public string DepartmentId { get; set; } = string.Empty;
    public int MaxCapacity { get; set; }
    public int CurrentEnrollment { get; set; }
    public string? TeacherId { get; set; }

    public TeacherRecord? Teacher { get; set; }
    public ICollection<EnrollmentRecord> Enrollments { get; set; } = new List<EnrollmentRecord>();
    public ICollection<GradeRecord> Grades { get; set; } = new List<GradeRecord>();
}

public class EnrollmentRecord
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public DateTime EnrolledAt { get; set; }
    public string Status { get; set; } = "Enrolled";

    public StudentRecord Student { get; set; } = null!;
    public CourseRecord Course { get; set; } = null!;
}

public class GradeRecord
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public double NumericScore { get; set; }
    public string LetterGrade { get; set; } = string.Empty;
    public double GradePoints { get; set; }
    public string Semester { get; set; } = "2026-S1";
    public string? UpdatedByTeacherId { get; set; }
    public string? Remarks { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public StudentRecord Student { get; set; } = null!;
    public CourseRecord Course { get; set; } = null!;
}

public class AuditLogRecord
{
    public int Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string EventType { get; set; } = "CourseEnrollment";
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
}

public class EmailOutboxRecord
{
    public int Id { get; set; }
    public string RecipientEmail { get; set; } = string.Empty;
    public string? RecipientName { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string TextBody { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string Status { get; set; } = "Pending";
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public string? LastError { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? NextAttemptAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public string? CreatedByEmail { get; set; }
}

public class RegistrationPeriodRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? DepartmentId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
