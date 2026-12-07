// SIMS.Infrastructure/Services/IEnrollmentDropService.cs
namespace SIMS.Infrastructure.Services;

public interface IEnrollmentDropService
{
    Task<(bool Success, string Message)> DropEnrollmentAsync(string studentId, string courseCode);
}
