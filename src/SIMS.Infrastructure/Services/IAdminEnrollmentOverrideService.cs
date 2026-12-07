// SIMS.Infrastructure/Services/IAdminEnrollmentOverrideService.cs
// Allows Admin to enroll a student while overriding eligibility checks with a mandatory audited reason (without altering SIMS.Domain/Application).

namespace SIMS.Infrastructure.Services;

public record AdminOverrideEnrollResult(bool Success, string Message);

public interface IAdminEnrollmentOverrideService
{
    Task<AdminOverrideEnrollResult> EnrollWithOverrideAsync(
        string studentId,
        string courseCode,
        string overrideReason,
        string adminEmail,
        CancellationToken cancellationToken = default);
}
