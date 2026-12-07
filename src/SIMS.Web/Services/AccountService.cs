// SIMS.Web/Services/AccountService.cs
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;

namespace SIMS.Web.Services;

public class AccountService : IAccountService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IStudentService _studentService;
    private readonly ITeacherService _teacherService;
    private readonly IAuditLogService _auditLogService;
    private readonly IClock _clock;
    private readonly ILogger<AccountService> _logger;

    public AccountService(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        IStudentService studentService,
        ITeacherService teacherService,
        IAuditLogService auditLogService,
        IClock clock,
        ILogger<AccountService> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _studentService = studentService;
        _teacherService = teacherService;
        _auditLogService = auditLogService;
        _clock = clock;
        _logger = logger;
    }

    public async Task<AuthOperationResult> LoginAsync(string email, string password, bool rememberMe)
    {
        var normalizedEmail = email.Trim();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user == null)
        {
            return new AuthOperationResult(false, ["Invalid email or password."]);
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return new AuthOperationResult(false, ["This account is locked. Contact an administrator."]);
        }

        var signInResult = await _signInManager.PasswordSignInAsync(
            user,
            password,
            isPersistent: rememberMe,
            lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
        {
            return new AuthOperationResult(false, ["Account locked due to multiple failed sign-in attempts."]);
        }

        if (!signInResult.Succeeded)
        {
            return new AuthOperationResult(false, ["Invalid email or password."]);
        }

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? SimsRoles.Student;
        _logger.LogInformation("User {Email} signed in with role {Role}.", user.Email, role);
        return new AuthOperationResult(true, [], role);
    }

    public AuthenticationProperties ConfigureExternalAuthenticationProperties(string provider, string redirectUrl)
    {
        return _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
    }

    public async Task<AuthOperationResult> CompleteGoogleLoginAsync()
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            return new AuthOperationResult(false, ["Không thể đọc thông tin xác thực từ Google. Vui lòng thử lại."]);
        }

        // Verify email_verified claim is explicitly true
        var emailVerifiedClaim = info.Principal.FindFirstValue("email_verified");
        if (!string.Equals(emailVerifiedClaim, "true", StringComparison.OrdinalIgnoreCase))
        {
            await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);
            return new AuthOperationResult(false, ["Tài khoản Google chưa xác minh địa chỉ email (email_verified)."]);
        }

        var email = info.Principal.FindFirstValue(ClaimTypes.Email)
            ?? info.Principal.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(email))
        {
            await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);
            return new AuthOperationResult(false, ["Google không trả về địa chỉ email hợp lệ."]);
        }

        // Authenticate-only: NEVER create a new user account on Google sign-in
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user == null)
        {
            await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);
            _logger.LogWarning("Rejected Google sign-in for unregistered email {Email}.", email);
            return new AuthOperationResult(false, ["Email này chưa được nhà trường đăng ký, vui lòng liên hệ quản trị viên."]);
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);
            return new AuthOperationResult(false, ["Tài khoản này đang bị khóa. Vui lòng liên hệ quản trị viên."]);
        }

        // Link Google external login to the Admin-created Identity account on first Google login
        var existingLogins = await _userManager.GetLoginsAsync(user);
        if (!existingLogins.Any(l =>
                string.Equals(l.LoginProvider, info.LoginProvider, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(l.ProviderKey, info.ProviderKey, StringComparison.Ordinal)))
        {
            var linkRes = await _userManager.AddLoginAsync(user, info);
            if (!linkRes.Succeeded)
            {
                await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);
                return new AuthOperationResult(false, linkRes.Errors.Select(e => e.Description).ToList());
            }
        }

        // Sign in with AuthMethod = "google" so MustChangePassword middleware does NOT force password change
        await _signInManager.SignInWithClaimsAsync(
            user,
            isPersistent: false,
            additionalClaims: [new Claim(SimsClaimTypes.AuthMethod, "google")]);
        await _signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? SimsRoles.Student;
        await _auditLogService.RecordAsync(
            "GoogleLoginSucceeded",
            user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            user.FullName,
            role,
            "GoogleOAuth",
            $"User {user.Email} signed in via Google OAuth.");

        _logger.LogInformation("User {Email} signed in via Google with role {Role}.", user.Email, role);
        return new AuthOperationResult(true, [], role);
    }

    public async Task<(bool Eligible, string? FullName, string? ResetToken)> GeneratePasswordResetTokenIfEligibleAsync(string email)
    {
        var normalized = email?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            return (false, null, null);

        var user = await _userManager.FindByEmailAsync(normalized);
        if (user == null || await _userManager.IsLockedOutAsync(user))
            return (false, null, null);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        await _auditLogService.RecordAsync(
            "PasswordResetRequested",
            user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            user.FullName,
            "Security",
            "ForgotPassword",
            $"Issued 1-hour password reset token for {user.Email}.");

        return (true, user.FullName, token);
    }

    public async Task<AuthOperationResult> ResetPasswordWithTokenAsync(string email, string token, string newPassword)
    {
        var normalized = email?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || string.IsNullOrWhiteSpace(token))
            return new AuthOperationResult(false, ["Invalid or expired password reset link."]);

        var user = await _userManager.FindByEmailAsync(normalized);
        if (user == null)
            return new AuthOperationResult(false, ["Invalid or expired password reset link."]);

        var res = await _userManager.ResetPasswordAsync(user, token, newPassword);
        if (!res.Succeeded)
        {
            return new AuthOperationResult(false, res.Errors.Select(e => e.Description).ToList());
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);
        }

        // SecurityStamp is automatically rotated by ResetPasswordAsync, invalidating reuse of the token
        await _auditLogService.RecordAsync(
            "PasswordResetCompleted",
            user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            user.FullName,
            "Security",
            "ResetPassword",
            $"Completed password reset via one-time token for {user.Email}.");

        _logger.LogInformation("User {Email} completed password reset via token.", user.Email);
        return new AuthOperationResult(true, []);
    }

    public Task LogoutAsync()
    {
        return _signInManager.SignOutAsync();
    }

    public async Task<AuthOperationResult> ChangePasswordAsync(
        ClaimsPrincipal principal,
        string currentPassword,
        string newPassword)
    {
        var user = await _userManager.GetUserAsync(principal);
        if (user == null)
            return new AuthOperationResult(false, ["User session could not be resolved."]);

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return new AuthOperationResult(false, result.Errors.Select(e => e.Description).ToList());
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);
        }

        await _signInManager.RefreshSignInAsync(user);
        _logger.LogInformation("User {Email} changed their password.", user.Email);
        return new AuthOperationResult(true, []);
    }

    public async Task<AuthOperationResult> UpdateProfileAsync(ClaimsPrincipal principal, string fullName)
    {
        var user = await _userManager.GetUserAsync(principal);
        if (user == null)
            return new AuthOperationResult(false, ["User session could not be resolved."]);

        var trimmed = fullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            return new AuthOperationResult(false, ["Full name is required."]);

        if (trimmed.Length > 150)
            return new AuthOperationResult(false, ["Full name cannot exceed 150 characters."]);

        if (UserDisplayHelper.IsRolePlaceholder(trimmed))
            return new AuthOperationResult(false, ["Full name cannot match a system role name."]);

        user.FullName = trimmed;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return new AuthOperationResult(false, updateResult.Errors.Select(e => e.Description).ToList());
        }

        if (!string.IsNullOrWhiteSpace(user.LinkedStudentId))
        {
            var studentRes = await _studentService.GetStudentByIdAsync(user.LinkedStudentId);
            if (studentRes.Success && studentRes.Data != null)
            {
                await _studentService.UpdateStudentProfileAsync(
                    user.LinkedStudentId,
                    trimmed,
                    studentRes.Data.Email);
            }
        }

        if (!string.IsNullOrWhiteSpace(user.LinkedTeacherId))
        {
            var teacher = await _teacherService.GetByTeacherIdAsync(user.LinkedTeacherId);
            if (teacher != null)
            {
                await _teacherService.UpdateAsync(
                    user.LinkedTeacherId,
                    trimmed,
                    teacher.Email,
                    teacher.DepartmentId);
            }
        }

        await _signInManager.RefreshSignInAsync(user);
        _logger.LogInformation("User {Email} updated their full name to {FullName}.", user.Email, trimmed);
        return new AuthOperationResult(true, []);
    }

    public async Task SyncSignedInUserFullNameAsync(ClaimsPrincipal principal, string fullName)
    {
        var user = await _userManager.GetUserAsync(principal);
        if (user == null)
            return;

        var trimmed = fullName?.Trim() ?? string.Empty;
        if (UserDisplayHelper.IsRolePlaceholder(trimmed))
            return;

        if (!string.Equals(user.FullName, trimmed, StringComparison.Ordinal))
        {
            user.FullName = trimmed;
            await _userManager.UpdateAsync(user);
        }

        await _signInManager.RefreshSignInAsync(user);
    }

    public async Task<CurrentUserContext?> GetCurrentUserContextAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
            return null;

        var user = await _userManager.GetUserAsync(principal);
        if (user == null)
            return null;

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? SimsRoles.Student;
        var email = user.Email ?? user.UserName ?? string.Empty;

        string? resolvedName = user.FullName;
        if (!string.IsNullOrWhiteSpace(user.LinkedStudentId))
        {
            var studentRes = await _studentService.GetStudentByIdAsync(user.LinkedStudentId);
            if (studentRes.Success && studentRes.Data != null && !UserDisplayHelper.IsRolePlaceholder(studentRes.Data.FullName))
            {
                resolvedName = studentRes.Data.FullName;
            }
        }

        var displayName = UserDisplayHelper.ResolveDisplayName(resolvedName, email);

        return new CurrentUserContext(
            user.Id,
            email,
            displayName,
            role,
            user.LinkedStudentId,
            user.LinkedTeacherId,
            user.MustChangePassword);
    }

    public async Task<List<UserAccountSummaryDto>> GetAllUsersAsync()
    {
        var users = await _userManager.Users
            .AsNoTracking()
            .OrderBy(u => u.Email)
            .ToListAsync();

        var result = new List<UserAccountSummaryDto>(users.Count);
        foreach (var u in users)
        {
            var roles = await _userManager.GetRolesAsync(u);
            var isLocked = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow;
            result.Add(new UserAccountSummaryDto(
                u.Id,
                u.FullName,
                u.Email ?? u.UserName ?? string.Empty,
                roles.FirstOrDefault() ?? "None",
                u.LinkedStudentId,
                u.LinkedTeacherId,
                isLocked,
                u.MustChangePassword,
                u.CreatedAtUtc));
        }

        return result;
    }

    public Task<int> CountUsersAsync()
    {
        return _userManager.Users.AsNoTracking().CountAsync();
    }

    public async Task<(bool Success, string Message)> ToggleLockoutAsync(string userId, string currentAdminUserId, string currentAdminEmail = "admin")
    {
        if (userId == currentAdminUserId)
            return (false, "You cannot lock your own administrator account.");

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return (false, "User account was not found.");

        var isCurrentlyLocked = await _userManager.IsLockedOutAsync(user);
        if (isCurrentlyLocked)
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
            await _auditLogService.RecordAsync(
                "AccountUnlocked",
                user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
                user.FullName,
                "Security",
                "Identity",
                $"Admin {currentAdminEmail} unlocked account {user.Email}.");
            return (true, $"Unlocked account {user.Email}.");
        }

        await _userManager.SetLockoutEnabledAsync(user, true);
        await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10));
        await _userManager.UpdateSecurityStampAsync(user);
        await _auditLogService.RecordAsync(
            "AccountLocked",
            user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            user.FullName,
            "Security",
            "Identity",
            $"Admin {currentAdminEmail} locked account {user.Email}.");
        return (true, $"Locked account {user.Email}.");
    }

    public async Task<(bool Success, string Message)> ChangeUserRoleAsync(string userId, string newRole, string currentAdminUserId, string currentAdminEmail = "admin")
    {
        if (!SimsRoles.All.Contains(newRole, StringComparer.OrdinalIgnoreCase))
            return (false, $"Invalid role '{newRole}'.");

        var canonicalRole = SimsRoles.All.First(r => r.Equals(newRole, StringComparison.OrdinalIgnoreCase));
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return (false, "User account was not found.");

        if (user.Id == currentAdminUserId && canonicalRole != SimsRoles.Admin)
            return (false, "You cannot demote your own administrator account.");

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Count > 0)
        {
            await _userManager.RemoveFromRolesAsync(user, currentRoles);
        }

        if (!await _roleManager.RoleExistsAsync(canonicalRole))
        {
            await _roleManager.CreateAsync(new IdentityRole(canonicalRole));
        }

        // Ensure linked profile exists when switching to Teacher or Student
        if (canonicalRole == SimsRoles.Teacher && string.IsNullOrWhiteSpace(user.LinkedTeacherId))
        {
            var tRes = await _teacherService.CreateAsync(null, user.FullName, user.Email ?? string.Empty, "DEP-CS");
            if (tRes.Success && tRes.Teacher != null)
            {
                user.LinkedTeacherId = tRes.Teacher.TeacherId;
                await _userManager.UpdateAsync(user);
            }
        }
        else if (canonicalRole == SimsRoles.Student && string.IsNullOrWhiteSpace(user.LinkedStudentId))
        {
            var generatedId = await GenerateUniqueStudentIdAsync();
            var sRes = await _studentService.RegisterStudentAsync(new StudentDto
            {
                StudentId = generatedId,
                FullName = user.FullName,
                Email = user.Email ?? $"{generatedId.ToLowerInvariant()}@sims.local",
                Gpa = 3.0,
                DepartmentId = "DEP-CS",
                EnrollmentDate = DateTime.UtcNow
            });
            if (sRes.Success && sRes.Data != null)
            {
                user.LinkedStudentId = sRes.Data.StudentId;
                await _userManager.UpdateAsync(user);
            }
        }

        await _userManager.AddToRoleAsync(user, canonicalRole);
        await _userManager.UpdateSecurityStampAsync(user);
        await _auditLogService.RecordAsync(
            "RoleChanged",
            user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            user.FullName,
            canonicalRole,
            "Identity",
            $"Admin {currentAdminEmail} changed role of {user.Email} to {canonicalRole}.");
        return (true, $"Changed role for {user.Email} to {canonicalRole}.");
    }

    private async Task<string> GenerateUniqueStudentIdAsync()
    {
        var existingIds = new List<string>();
        await foreach (var s in _studentService.GetAllStudentsStreamAsync())
        {
            existingIds.Add(s.StudentId);
        }

        return StudentIdGenerator.GenerateNext(existingIds, _clock.VietnamToday.Year);
    }
}
