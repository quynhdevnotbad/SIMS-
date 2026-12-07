// SIMS.Infrastructure/Services/IRegistrationPeriodService.cs
// Manages course registration periods (GMT+7 inclusive date range, optional department scope) and evaluates Student eligibility windows.

namespace SIMS.Infrastructure.Services;

public record RegistrationPeriodDto(
    int Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsEnabled,
    string? DepartmentId,
    bool IsCurrentlyOpen,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public record StudentRegistrationWindowStatus(
    bool IsOpen,
    RegistrationPeriodDto? ActivePeriod,
    DateOnly TodayVietnam);

public interface IRegistrationPeriodService
{
    Task<List<RegistrationPeriodDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<RegistrationPeriodDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<StudentRegistrationWindowStatus> GetStatusForStudentAsync(
        string? departmentId,
        CancellationToken cancellationToken = default);

    Task<(bool Success, string Message, RegistrationPeriodDto? Period)> CreateAsync(
        string name,
        DateOnly startDate,
        DateOnly endDate,
        bool isEnabled,
        string? departmentId,
        string adminEmail,
        CancellationToken cancellationToken = default);

    Task<(bool Success, string Message)> UpdateAsync(
        int id,
        string name,
        DateOnly startDate,
        DateOnly endDate,
        bool isEnabled,
        string? departmentId,
        string adminEmail,
        CancellationToken cancellationToken = default);

    Task<(bool Success, string Message)> ToggleEnabledAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default);

    Task<(bool Success, string Message)> DeleteAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default);
}
