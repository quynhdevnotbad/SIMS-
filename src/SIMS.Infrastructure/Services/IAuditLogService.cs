// SIMS.Infrastructure/Services/IAuditLogService.cs
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public interface IAuditLogService
{
    Task<List<AuditLogRecord>> GetRecentAsync(int take = 200);
    Task<PagedResult<AuditLogRecord>> GetPagedAsync(string? eventType, int page, int pageSize);
    Task<List<string>> GetEventTypesAsync();
    Task<int> CountAsync();
    Task RecordAsync(string eventType, string studentId, string studentName, string courseCode, string courseTitle, string details);
}
