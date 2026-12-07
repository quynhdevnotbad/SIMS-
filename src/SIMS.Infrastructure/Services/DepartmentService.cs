// SIMS.Infrastructure/Services/DepartmentService.cs
using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class DepartmentService : IDepartmentService
{
    private readonly SimsDbContext _db;

    public DepartmentService(SimsDbContext db)
    {
        _db = db;
    }

    public Task<List<DepartmentRecord>> GetAllAsync()
    {
        return _db.Departments
            .AsNoTracking()
            .OrderBy(d => d.DepartmentId)
            .ToListAsync();
    }

    public async Task<List<DepartmentSummaryDto>> GetAllSummariesAsync()
    {
        var depts = await GetAllAsync();
        var studentCounts = await _db.Students.AsNoTracking()
            .GroupBy(s => s.DepartmentId)
            .Select(g => new { Dept = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Dept, x => x.Count, StringComparer.OrdinalIgnoreCase);

        var courseCounts = await _db.Courses.AsNoTracking()
            .GroupBy(c => c.DepartmentId)
            .Select(g => new { Dept = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Dept, x => x.Count, StringComparer.OrdinalIgnoreCase);

        var teacherCounts = await _db.Teachers.AsNoTracking()
            .GroupBy(t => t.DepartmentId)
            .Select(g => new { Dept = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Dept, x => x.Count, StringComparer.OrdinalIgnoreCase);

        return depts.Select(d => new DepartmentSummaryDto(
            d.DepartmentId,
            d.Name,
            d.Description,
            studentCounts.GetValueOrDefault(d.DepartmentId, 0),
            courseCounts.GetValueOrDefault(d.DepartmentId, 0),
            teacherCounts.GetValueOrDefault(d.DepartmentId, 0)
        )).ToList();
    }

    public Task<DepartmentRecord?> GetByIdAsync(string departmentId)
    {
        if (string.IsNullOrWhiteSpace(departmentId))
            return Task.FromResult<DepartmentRecord?>(null);

        var id = departmentId.Trim().ToUpperInvariant();
        return _db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == id);
    }

    public Task<bool> ExistsAsync(string departmentId)
    {
        if (string.IsNullOrWhiteSpace(departmentId))
            return Task.FromResult(false);

        var id = departmentId.Trim().ToUpperInvariant();
        return _db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentId == id);
    }

    public async Task<(bool Success, string Message)> CreateAsync(string departmentId, string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(departmentId) || string.IsNullOrWhiteSpace(name))
            return (false, "Department ID and name are required.");

        var id = departmentId.Trim().ToUpperInvariant();
        if (await _db.Departments.AnyAsync(d => d.DepartmentId == id))
            return (false, $"Department '{id}' already exists.");

        _db.Departments.Add(new DepartmentRecord
        {
            DepartmentId = id,
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return (true, $"Created department {id} ({name.Trim()}).");
    }

    public async Task<(bool Success, string Message)> UpdateAsync(string departmentId, string name, string? description)
    {
        var id = departmentId.Trim().ToUpperInvariant();
        var existing = await _db.Departments.FirstOrDefaultAsync(d => d.DepartmentId == id);
        if (existing == null)
            return (false, $"Department '{id}' was not found.");

        existing.Name = name.Trim();
        existing.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        await _db.SaveChangesAsync();
        return (true, $"Updated department {id}.");
    }

    public async Task<(bool Success, string Message)> DeleteAsync(string departmentId)
    {
        var id = departmentId.Trim().ToUpperInvariant();
        var existing = await _db.Departments.FirstOrDefaultAsync(d => d.DepartmentId == id);
        if (existing == null)
            return (false, $"Department '{id}' was not found.");

        var studentCount = await _db.Students.AsNoTracking().CountAsync(s => s.DepartmentId == id);
        var courseCount = await _db.Courses.AsNoTracking().CountAsync(c => c.DepartmentId == id);
        var teacherCount = await _db.Teachers.AsNoTracking().CountAsync(t => t.DepartmentId == id);
        if (studentCount > 0 || courseCount > 0 || teacherCount > 0)
        {
            return (false, $"Department '{id}' ({existing.Name}) cannot be deleted because it is referenced by {studentCount} student(s), {courseCount} course(s), and {teacherCount} teacher(s).");
        }

        _db.Departments.Remove(existing);
        await _db.SaveChangesAsync();
        return (true, $"Deleted department {id}.");
    }
}
