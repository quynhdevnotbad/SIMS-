// SIMS.Infrastructure/Identity/ApplicationUser.cs
using Microsoft.AspNetCore.Identity;

namespace SIMS.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Links a Student user account to their StudentRecord.StudentId (enforces server-side ownership).
    /// </summary>
    public string? LinkedStudentId { get; set; }

    /// <summary>
    /// Links a Teacher user account to their TeacherRecord.TeacherId (scopes courses and rosters).
    /// </summary>
    public string? LinkedTeacherId { get; set; }

    /// <summary>
    /// Forces password change on first password-based sign-in (true for Admin-provisioned accounts, false for demo seed accounts).
    /// </summary>
    public bool MustChangePassword { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
