// SIMS.Infrastructure/Identity/SimsRoles.cs
namespace SIMS.Infrastructure.Identity;

public static class SimsRoles
{
    public const string Admin = "Admin";
    public const string Teacher = "Teacher";
    public const string Student = "Student";

    public static readonly string[] All = [Admin, Teacher, Student];
    public static readonly string[] SelfRegistrable = [Student, Teacher];
}
