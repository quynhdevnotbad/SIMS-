// SIMS.Infrastructure/Services/StudentQueryService.cs
// Server-side DB pagination (Skip/Take at SQL level) and O(1) streaming CSV export for Students.

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class StudentQueryService : IStudentQueryService
{
    private static readonly int[] AllowedPageSizes = [20, 50, 100];
    private readonly SimsDbContext _db;

    public StudentQueryService(SimsDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<Student>> GetPagedAsync(
        string? search,
        string? department,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize)
    {
        var normalizedSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 20;
        var query = BuildFilteredQuery(search, department);

        var totalCount = await query.CountAsync();
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)normalizedSize);
        var safePage = Math.Clamp(page, 1, totalPages);

        var desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "fullname" or "name" => desc ? query.OrderByDescending(s => s.FullName) : query.OrderBy(s => s.FullName),
            "email" => desc ? query.OrderByDescending(s => s.Email) : query.OrderBy(s => s.Email),
            "department" => desc ? query.OrderByDescending(s => s.DepartmentId).ThenBy(s => s.StudentId) : query.OrderBy(s => s.DepartmentId).ThenBy(s => s.StudentId),
            "gpa" => desc ? query.OrderByDescending(s => s.Gpa).ThenBy(s => s.StudentId) : query.OrderBy(s => s.Gpa).ThenBy(s => s.StudentId),
            _ => desc ? query.OrderByDescending(s => s.StudentId) : query.OrderBy(s => s.StudentId)
        };

        var records = await query
            .Skip((safePage - 1) * normalizedSize)
            .Take(normalizedSize)
            .ToListAsync();

        var items = records.Select(EfStudentRepository.MapToDomain).ToList();
        return new PagedResult<Student>(items, totalCount, safePage, normalizedSize);
    }

    public Task<List<string>> GetDepartmentsInUseAsync()
    {
        return _db.Students
            .AsNoTracking()
            .Select(s => s.DepartmentId)
            .Distinct()
            .OrderBy(d => d)
            .ToListAsync();
    }

    public async Task<Dictionary<string, int>> GetCountByDepartmentAsync()
    {
        var grouped = await _db.Students
            .AsNoTracking()
            .GroupBy(s => s.DepartmentId)
            .Select(g => new { Department = g.Key, Count = g.Count() })
            .OrderBy(x => x.Department)
            .ToListAsync();

        return grouped.ToDictionary(x => x.Department, x => x.Count, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<Dictionary<string, StudentReferenceCounts>> GetReferenceCountsByStudentsAsync(IEnumerable<string> studentIds)
    {
        var ids = studentIds
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        if (ids.Count == 0)
            return new Dictionary<string, StudentReferenceCounts>(StringComparer.OrdinalIgnoreCase);

        var enrollments = await _db.Enrollments.AsNoTracking()
            .Where(e => ids.Contains(e.StudentId))
            .GroupBy(e => e.StudentId)
            .Select(g => new { StudentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StudentId, x => x.Count, StringComparer.OrdinalIgnoreCase);

        var grades = await _db.GradeRecords.AsNoTracking()
            .Where(g => ids.Contains(g.StudentId))
            .GroupBy(g => g.StudentId)
            .Select(g => new { StudentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StudentId, x => x.Count, StringComparer.OrdinalIgnoreCase);

        var map = new Dictionary<string, StudentReferenceCounts>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            enrollments.TryGetValue(id, out var eCount);
            grades.TryGetValue(id, out var gCount);
            map[id] = new StudentReferenceCounts(eCount, gCount);
        }
        return map;
    }

    public async Task<StudentReferenceCounts> GetReferenceCountsAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return new StudentReferenceCounts(0, 0);

        var normalized = studentId.Trim().ToUpperInvariant();
        var eCount = await _db.Enrollments.AsNoTracking().CountAsync(e => e.StudentId == normalized);
        var gCount = await _db.GradeRecords.AsNoTracking().CountAsync(g => g.StudentId == normalized);
        return new StudentReferenceCounts(eCount, gCount);
    }

    public async Task WriteStudentsCsvAsync(
        Stream output,
        string? search,
        string? department,
        CancellationToken cancellationToken = default)
    {
        var query = BuildFilteredQuery(search, department)
            .OrderBy(s => s.StudentId);

        await using var writer = new StreamWriter(output, new UTF8Encoding(false), 4096, leaveOpen: true);
        await writer.WriteLineAsync("StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate");

        await foreach (var s in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            var line = string.Join(",",
                EscapeCsv(s.StudentId),
                EscapeCsv(s.FullName),
                EscapeCsv(s.Email),
                s.Gpa.ToString("F2", CultureInfo.InvariantCulture),
                EscapeCsv(s.DepartmentId),
                s.EnrollmentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            await writer.WriteLineAsync(line);
        }

        await writer.FlushAsync(cancellationToken);
    }

    private IQueryable<StudentRecord> BuildFilteredQuery(string? search, string? department)
    {
        var query = _db.Students.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(department))
        {
            var dept = department.Trim().ToUpperInvariant();
            query = query.Where(s => s.DepartmentId == dept);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLower();
            query = query.Where(s =>
                s.StudentId.ToLower().Contains(q) ||
                s.FullName.ToLower().Contains(q) ||
                s.Email.ToLower().Contains(q));
        }

        return query;
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
