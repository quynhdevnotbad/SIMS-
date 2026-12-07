// SIMS.Infrastructure/Identity/SimsUserClaimsPrincipalFactory.cs
// Emits the canonical "full_name" claim into the Identity principal (preferring linked Student/Teacher record names).

using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Identity;

public class SimsUserClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    private readonly SimsDbContext _db;

    public SimsUserClaimsPrincipalFactory(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IOptions<IdentityOptions> optionsAccessor,
        SimsDbContext db)
        : base(userManager, roleManager, optionsAccessor)
    {
        _db = db;
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        string? resolvedName = user.FullName;

        // For Student accounts linked to a Student record, prefer the Student record's FullName.
        if (!string.IsNullOrWhiteSpace(user.LinkedStudentId))
        {
            var studentName = await _db.Students
                .AsNoTracking()
                .Where(s => s.StudentId == user.LinkedStudentId)
                .Select(s => s.FullName)
                .FirstOrDefaultAsync();

            if (!UserDisplayHelper.IsRolePlaceholder(studentName))
            {
                resolvedName = studentName;
            }
        }
        else if (!string.IsNullOrWhiteSpace(user.LinkedTeacherId) && UserDisplayHelper.IsRolePlaceholder(resolvedName))
        {
            var teacherName = await _db.Teachers
                .AsNoTracking()
                .Where(t => t.TeacherId == user.LinkedTeacherId)
                .Select(t => t.FullName)
                .FirstOrDefaultAsync();

            if (!UserDisplayHelper.IsRolePlaceholder(teacherName))
            {
                resolvedName = teacherName;
            }
        }

        var displayName = UserDisplayHelper.ResolveDisplayName(resolvedName, user.Email ?? user.UserName);

        var existingFullName = identity.FindFirst(SimsClaimTypes.FullName);
        if (existingFullName != null)
        {
            identity.RemoveClaim(existingFullName);
        }
        identity.AddClaim(new Claim(SimsClaimTypes.FullName, displayName));

        if (!string.IsNullOrWhiteSpace(user.Email) && !identity.HasClaim(c => c.Type == ClaimTypes.Email))
        {
            identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));
        }

        var existingMustChange = identity.FindFirst(SimsClaimTypes.MustChangePassword);
        if (existingMustChange != null)
        {
            identity.RemoveClaim(existingMustChange);
        }
        identity.AddClaim(new Claim(
            SimsClaimTypes.MustChangePassword,
            user.MustChangePassword ? "true" : "false"));

        return identity;
    }
}
