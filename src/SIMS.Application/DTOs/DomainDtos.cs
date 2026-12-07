// SIMS.Application/DTOs/DomainDtos.cs
namespace SIMS.Application.DTOs;

public class StudentDto
{
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public double Gpa { get; set; }
    public string DepartmentId { get; set; } = "DEP-CS";
    public DateTime? EnrollmentDate { get; set; }
}

public class CourseDto
{
    public string CourseCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Credits { get; set; }
    public string DepartmentId { get; set; } = string.Empty;
    public int MaxCapacity { get; set; }
}

public class EnrollmentDto
{
    public string StudentId { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public DateTime? EnrolledAt { get; set; }
    public string Status { get; set; } = "Enrolled";
}

public class PersonDto
{
    public string Code { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DepartmentId { get; set; } = "DEP-CS";
    public double Gpa { get; set; } = 3.0;
}

public class CsvRecordDto
{
    public int LineNumber { get; set; }
    public string RecordId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}

public class CsvImportSummaryDto
{
    public int TotalRead { get; set; }
    public int ImportedCount { get; set; }
    public int DuplicateCount { get; set; }
    public int CorruptCount { get; set; }
    public TimeSpan ElapsedDuration { get; set; }
    public List<string> ErrorLog { get; set; } = new();
}
