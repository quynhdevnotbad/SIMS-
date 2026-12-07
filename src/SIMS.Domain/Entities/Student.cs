// SIMS.Domain/Entities/Student.cs
// Demonstrates OOP Encapsulation and Inheritance from Person base class.

namespace SIMS.Domain.Entities;

public class Student : Person
{
    private readonly List<AcademicRecord> _academicRecords = new();

    public string StudentId => Id;
    public double Gpa { get; private set; }
    public string DepartmentId { get; private set; }
    public DateTime EnrollmentDate { get; private set; }
    public IReadOnlyCollection<AcademicRecord> AcademicRecords => _academicRecords.AsReadOnly();

    public Student(
        string studentId, 
        string fullName, 
        string email, 
        double gpa, 
        string departmentId, 
        DateTime enrollmentDate) 
        : base(studentId, fullName, email)
    {
        if (gpa < 0.0 || gpa > 4.0)
            throw new ArgumentOutOfRangeException(nameof(gpa), "GPA must be between 0.0 and 4.0.");
        if (string.IsNullOrWhiteSpace(departmentId))
            throw new ArgumentException("Department ID cannot be empty.", nameof(departmentId));

        Gpa = gpa;
        DepartmentId = departmentId.Trim().ToUpperInvariant();
        EnrollmentDate = enrollmentDate;
    }

    // Overload constructor for default department
    public Student(string studentId, string fullName, string email, double gpa, DateTime enrollmentDate)
        : this(studentId, fullName, email, gpa, "DEP-CS", enrollmentDate)
    {
    }

    /// <summary>Updates GPA with domain invariant guard.</summary>
    public void UpdateGpa(double newGpa)
    {
        if (newGpa < 0.0 || newGpa > 4.0)
            throw new ArgumentOutOfRangeException(nameof(newGpa), "GPA must be between 0.0 and 4.0.");
        Gpa = newGpa;
    }

    /// <summary>Updates student profile fields with validation.</summary>
    public void UpdateProfile(string fullName, string email)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name cannot be empty.", nameof(fullName));
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            throw new ArgumentException("A valid email address is required.", nameof(email));

        FullName = fullName.Trim();
        Email = email;
    }

    /// <summary>Composition relationship: Student strictly owns AcademicRecord.</summary>
    public void AddAcademicRecord(AcademicRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _academicRecords.Add(record);
    }

    public override string GetRole() => "Student";
}
