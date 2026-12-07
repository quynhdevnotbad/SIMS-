// SIMS.Infrastructure/Services/AuditLogService.cs
using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class AuditLogService : IAuditLogService
{
    private static readonly int[] AllowedPageSizes = [20, 50, 100];
    private readonly SimsDbContext _db;

    public AuditLogService(SimsDbContext db)
    {
        _db = db;
    }

    public Task<List<AuditLogRecord>> GetRecentAsync(int take = 200)
    {
        var limit = Math.Clamp(take, 1, 500);
        return _db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .Take(limit)
            .ToListAsync();
    }

    public async Task<PagedResult<AuditLogRecord>> GetPagedAsync(string? eventType, int page, int pageSize)
    {
        var normalizedSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 20;
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            var et = eventType.Trim();
            query = query.Where(a => a.EventType == et);
        }

        var totalCount = await query.CountAsync();
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)normalizedSize);
        var safePage = Math.Clamp(page, 1, totalPages);

        var items = await query
            .OrderByDescending(a => a.Timestamp)
            .ThenByDescending(a => a.Id)
            .Skip((safePage - 1) * normalizedSize)
            .Take(normalizedSize)
            .ToListAsync();

        return new PagedResult<AuditLogRecord>(items, totalCount, safePage, normalizedSize);
    }

    public Task<List<string>> GetEventTypesAsync()
    {
        return _db.AuditLogs
            .AsNoTracking()
            .Select(a => a.EventType)
            .Distinct()
            .OrderBy(t => t)
            .ToListAsync();
    }

    public Task<int> CountAsync()
    {
        return _db.AuditLogs.AsNoTracking().CountAsync();
    }

    public async Task RecordAsync(
        string eventType,
        string studentId,
        string studentName,
        string courseCode,
        string courseTitle,
        string details)
    {
        _db.AuditLogs.Add(new AuditLogRecord
        {
            Timestamp = DateTime.UtcNow,
            EventType = eventType,
            StudentId = studentId,
            StudentName = studentName,
            CourseCode = courseCode,
            CourseTitle = courseTitle,
            Details = details
        });
        await _db.SaveChangesAsync();
    }
}
