// SIMS.Infrastructure/Services/RegistrationPeriodService.cs
// EF Core implementation of course registration period management with GMT+7 inclusive date evaluation and AuditLog tracking.

using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class RegistrationPeriodService : IRegistrationPeriodService
{
    private readonly SimsDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogService _auditLog;

    public RegistrationPeriodService(
        SimsDbContext db,
        IClock clock,
        IAuditLogService auditLog)
    {
        _db = db;
        _clock = clock;
        _auditLog = auditLog;
    }

    public async Task<List<RegistrationPeriodDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var today = _clock.VietnamToday;
        var rows = await _db.RegistrationPeriods
            .AsNoTracking()
            .OrderByDescending(p => p.StartDate)
            .ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);

        return rows.Select(p => MapToDto(p, today)).ToList();
    }

    public async Task<RegistrationPeriodDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await _db.RegistrationPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        return row == null ? null : MapToDto(row, _clock.VietnamToday);
    }

    public async Task<StudentRegistrationWindowStatus> GetStatusForStudentAsync(
        string? departmentId,
        CancellationToken cancellationToken = default)
    {
        var today = _clock.VietnamToday;
        var dept = string.IsNullOrWhiteSpace(departmentId) ? null : departmentId.Trim().ToUpperInvariant();

        // Overlapping periods: if ANY enabled period covers today (inclusive GMT+7) and applies to all or student's department, registration is open.
        var matching = await _db.RegistrationPeriods
            .AsNoTracking()
            .Where(p => p.IsEnabled &&
                        p.StartDate <= today &&
                        p.EndDate >= today &&
                        (p.DepartmentId == null || (dept != null && p.DepartmentId == dept)))
            .OrderByDescending(p => p.EndDate)
            .ThenBy(p => p.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return new StudentRegistrationWindowStatus(
            IsOpen: matching != null,
            ActivePeriod: matching == null ? null : MapToDto(matching, today),
            TodayVietnam: today);
    }

    public async Task<(bool Success, string Message, RegistrationPeriodDto? Period)> CreateAsync(
        string name,
        DateOnly startDate,
        DateOnly endDate,
        bool isEnabled,
        string? departmentId,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
            return (false, "Registration period name is required.", null);
        if (cleanName.Length > 150)
            return (false, "Registration period name cannot exceed 150 characters.", null);
        if (endDate < startDate)
            return (false, "End date cannot be earlier than start date.", null);

        string? normalizedDept = null;
        if (!string.IsNullOrWhiteSpace(departmentId))
        {
            normalizedDept = departmentId.Trim().ToUpperInvariant();
            if (!await _db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentId == normalizedDept, cancellationToken))
                return (false, $"Department '{normalizedDept}' does not exist.", null);
        }

        var now = _clock.UtcNow;
        var record = new RegistrationPeriodRecord
        {
            Name = cleanName,
            StartDate = startDate,
            EndDate = endDate,
            IsEnabled = isEnabled,
            DepartmentId = normalizedDept,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.RegistrationPeriods.Add(record);
        await _db.SaveChangesAsync(cancellationToken);

        var scopeLabel = normalizedDept ?? "ALL";
        await _auditLog.RecordAsync(
            "RegistrationPeriodCreated",
            "PERIOD",
            cleanName,
            scopeLabel,
            $"{startDate:dd/MM/yyyy} - {endDate:dd/MM/yyyy}",
            $"Admin {adminEmail} created registration period '{cleanName}' ({startDate:dd/MM/yyyy} - {endDate:dd/MM/yyyy}, Dept: {scopeLabel}, Enabled: {isEnabled}).");

        return (true, $"Created registration period '{cleanName}'.", MapToDto(record, _clock.VietnamToday));
    }

    public async Task<(bool Success, string Message)> UpdateAsync(
        int id,
        string name,
        DateOnly startDate,
        DateOnly endDate,
        bool isEnabled,
        string? departmentId,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var record = await _db.RegistrationPeriods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (record == null)
            return (false, $"Registration period #{id} was not found.");

        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
            return (false, "Registration period name is required.");
        if (cleanName.Length > 150)
            return (false, "Registration period name cannot exceed 150 characters.");
        if (endDate < startDate)
            return (false, "End date cannot be earlier than start date.");

        string? normalizedDept = null;
        if (!string.IsNullOrWhiteSpace(departmentId))
        {
            normalizedDept = departmentId.Trim().ToUpperInvariant();
            if (!await _db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentId == normalizedDept, cancellationToken))
                return (false, $"Department '{normalizedDept}' does not exist.");
        }

        record.Name = cleanName;
        record.StartDate = startDate;
        record.EndDate = endDate;
        record.IsEnabled = isEnabled;
        record.DepartmentId = normalizedDept;
        record.UpdatedAtUtc = _clock.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);

        var scopeLabel = normalizedDept ?? "ALL";
        await _auditLog.RecordAsync(
            "RegistrationPeriodUpdated",
            "PERIOD",
            cleanName,
            scopeLabel,
            $"{startDate:dd/MM/yyyy} - {endDate:dd/MM/yyyy}",
            $"Admin {adminEmail} updated registration period #{id} '{cleanName}' ({startDate:dd/MM/yyyy} - {endDate:dd/MM/yyyy}, Dept: {scopeLabel}, Enabled: {isEnabled}).");

        return (true, $"Updated registration period '{cleanName}'.");
    }

    public async Task<(bool Success, string Message)> ToggleEnabledAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var record = await _db.RegistrationPeriods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (record == null)
            return (false, $"Registration period #{id} was not found.");

        record.IsEnabled = !record.IsEnabled;
        record.UpdatedAtUtc = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var stateText = record.IsEnabled ? "enabled" : "disabled";
        await _auditLog.RecordAsync(
            "RegistrationPeriodToggled",
            "PERIOD",
            record.Name,
            record.DepartmentId ?? "ALL",
            stateText,
            $"Admin {adminEmail} {stateText} registration period #{id} '{record.Name}'.");

        return (true, $"Registration period '{record.Name}' is now {stateText}.");
    }

    public async Task<(bool Success, string Message)> DeleteAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var record = await _db.RegistrationPeriods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (record == null)
            return (false, $"Registration period #{id} was not found.");

        var name = record.Name;
        var dept = record.DepartmentId ?? "ALL";
        _db.RegistrationPeriods.Remove(record);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLog.RecordAsync(
            "RegistrationPeriodDeleted",
            "PERIOD",
            name,
            dept,
            $"{record.StartDate:dd/MM/yyyy} - {record.EndDate:dd/MM/yyyy}",
            $"Admin {adminEmail} deleted registration period #{id} '{name}'.");

        return (true, $"Deleted registration period '{name}'.");
    }

    private static RegistrationPeriodDto MapToDto(RegistrationPeriodRecord p, DateOnly todayVietnam)
    {
        var openNow = p.IsEnabled && p.StartDate <= todayVietnam && p.EndDate >= todayVietnam;
        return new RegistrationPeriodDto(
            p.Id,
            p.Name,
            p.StartDate,
            p.EndDate,
            p.IsEnabled,
            p.DepartmentId,
            openNow,
            p.CreatedAtUtc,
            p.UpdatedAtUtc);
    }
}
