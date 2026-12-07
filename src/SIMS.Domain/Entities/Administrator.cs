// SIMS.Domain/Entities/Administrator.cs
// Demonstrates OOP Inheritance and Polymorphic Role Dispatch.

namespace SIMS.Domain.Entities;

public class Administrator : Person
{
    public string AdminId => Id;
    public string DepartmentId { get; private set; }
    public string AccessLevel { get; private set; }

    public Administrator(string adminId, string fullName, string email, string departmentId = "DEP-ADMIN", string accessLevel = "SuperAdmin")
        : base(adminId, fullName, email)
    {
        if (string.IsNullOrWhiteSpace(departmentId))
            throw new ArgumentException("Department ID cannot be empty.", nameof(departmentId));

        DepartmentId = departmentId.Trim().ToUpperInvariant();
        AccessLevel = accessLevel.Trim();
    }

    public override string GetRole() => "Administrator";
}
