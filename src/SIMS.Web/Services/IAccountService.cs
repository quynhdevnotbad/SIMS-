// SIMS.Web/Services/IAccountService.cs
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace SIMS.Web.Services;

public record CurrentUserContext(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? LinkedStudentId,
    string? LinkedTeacherId,
    bool MustChangePassword = false);

public record AuthOperationResult(bool Success, List<string> Errors, string? AssignedRole = null);

public record UserAccountSummaryDto(
    string Id,
    string FullName,
    string Email,
    string Role,
    string? LinkedStudentId,
    string? LinkedTeacherId,
    bool IsLockedOut,
    bool MustChangePassword,
    DateTime CreatedAtUtc);

public interface IAccountService
{
    Task<AuthOperationResult> LoginAsync(string email, string password, bool rememberMe);
    AuthenticationProperties ConfigureExternalAuthenticationProperties(string provider, string redirectUrl);
    Task<AuthOperationResult> CompleteGoogleLoginAsync();
    Task<(bool Eligible, string? FullName, string? ResetToken)> GeneratePasswordResetTokenIfEligibleAsync(string email);
    Task<AuthOperationResult> ResetPasswordWithTokenAsync(string email, string token, string newPassword);
    Task<AuthOperationResult> ChangePasswordAsync(ClaimsPrincipal principal, string currentPassword, string newPassword);
    Task<AuthOperationResult> UpdateProfileAsync(ClaimsPrincipal principal, string fullName);
    Task SyncSignedInUserFullNameAsync(ClaimsPrincipal principal, string fullName);
    Task LogoutAsync();
    Task<CurrentUserContext?> GetCurrentUserContextAsync(ClaimsPrincipal principal);

    // Admin user management
    Task<List<UserAccountSummaryDto>> GetAllUsersAsync();
    Task<int> CountUsersAsync();
    Task<(bool Success, string Message)> ToggleLockoutAsync(string userId, string currentAdminUserId, string currentAdminEmail = "admin");
    Task<(bool Success, string Message)> ChangeUserRoleAsync(string userId, string newRole, string currentAdminUserId, string currentAdminEmail = "admin");
}
