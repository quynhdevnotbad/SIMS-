// SIMS.Infrastructure/Services/IAdminProvisioningService.cs
// Atomic Admin-only provisioning of Student/Teacher academic profiles + Identity accounts inside a single DB transaction.

namespace SIMS.Infrastructure.Services;

public record AdminCreateStudentRequest(
    string? StudentId,
    string FullName,
    string Email,
    double Gpa,
    string DepartmentId,
    string PasswordMode,
    string? ManualPassword,
    string EmailDeliveryMode,
    string AdminEmail);

public record AdminCreateTeacherRequest(
    string? TeacherId,
    string FullName,
    string Email,
    string DepartmentId,
    string PasswordMode,
    string? ManualPassword,
    string EmailDeliveryMode,
    string AdminEmail);

public record AdminProvisionResult(
    bool Success,
    List<string> Errors,
    string? RecordId = null,
    string? UserId = null,
    string? Email = null,
    string? FullName = null,
    string? Role = null,
    string? GeneratedPassword = null,
    string? ResetToken = null,
    string EmailDeliveryMode = "TempPassword");

public interface IAdminProvisioningService
{
    Task<AdminProvisionResult> CreateStudentWithAccountAsync(
        AdminCreateStudentRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminProvisionResult> CreateTeacherWithAccountAsync(
        AdminCreateTeacherRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminProvisionResult> ResetUserPasswordAsync(
        string userId,
        string adminEmail,
        string passwordMode = "Auto",
        string? manualPassword = null,
        string emailDeliveryMode = "TempPassword",
        CancellationToken cancellationToken = default);

    Task<AdminProvisionResult> PrepareResendAccountEmailAsync(
        string userId,
        string adminEmail,
        CancellationToken cancellationToken = default);
}
