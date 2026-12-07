// SIMS.Domain/Entities/Faculty.cs
// Demonstrates OOP Inheritance and Polymorphic Role Dispatch.

namespace SIMS.Domain.Entities;

public class Faculty : Person
{
    public string FacultyId => Id;
    public string DepartmentId { get; private set; }
    public string OfficeLocation { get; private set; }

    public Faculty(string facultyId, string fullName, string email, string departmentId, string officeLocation = "Building A, Room 301")
        : base(facultyId, fullName, email)
    {
        if (string.IsNullOrWhiteSpace(departmentId))
            throw new ArgumentException("Department ID cannot be empty.", nameof(departmentId));

        DepartmentId = departmentId.Trim().ToUpperInvariant();
        OfficeLocation = officeLocation.Trim();
    }

    public override string GetRole() => "Faculty";
}
