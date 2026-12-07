// SIMS.Infrastructure/Persistence/Ef/EfStudentRepository.cs
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence.Ef;

public class EfStudentRepository : IStudentRepository
{
    private readonly SimsDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ILogger<EfStudentRepository> _logger;

    public EfStudentRepository(
        SimsDbContext db,
        IMemoryCache cache,
        ILogger<EfStudentRepository> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Student?> GetByIdAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return null;

        var normalized = studentId.Trim().ToUpperInvariant();
        var record = await _db.Students
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.StudentId == normalized);

        return record == null ? null : MapToDomain(record);
    }

    public async IAsyncEnumerable<Student> GetAllStreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = _db.Students
            .AsNoTracking()
            .OrderBy(s => s.StudentId)
            .AsAsyncEnumerable();

        await foreach (var record in query.WithCancellation(cancellationToken))
        {
            yield return MapToDomain(record);
        }
    }

    public Task<int> CountAsync()
    {
        return _db.Students.AsNoTracking().CountAsync();
    }

    public async Task<bool> AddAsync(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        try
        {
            var record = MapToRecord(student);
            await _db.Students.AddAsync(record);
            await _db.SaveChangesAsync();
            InvalidateCache(student.StudentId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to insert student {StudentId} into database.", student.StudentId);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> UpdateAsync(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        try
        {
            var normalized = student.StudentId.Trim().ToUpperInvariant();
            var existing = await _db.Students.FirstOrDefaultAsync(s => s.StudentId == normalized);
            if (existing == null)
                return false;

            existing.FullName = student.FullName;
            existing.Email = student.Email;
            existing.Gpa = student.Gpa;
            existing.DepartmentId = student.DepartmentId;
            existing.EnrollmentDate = student.EnrollmentDate;

            await _db.SaveChangesAsync();
            InvalidateCache(student.StudentId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update student {StudentId}.", student.StudentId);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> DeleteAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return false;

        try
        {
            var normalized = studentId.Trim().ToUpperInvariant();
            var existing = await _db.Students.FirstOrDefaultAsync(s => s.StudentId == normalized);
            if (existing == null)
                return false;

            // Decrement CurrentEnrollment on courses where this student was enrolled
            var enrolledCourses = await _db.Enrollments
                .Where(e => e.StudentId == normalized)
                .Select(e => e.CourseCode)
                .ToListAsync();

            if (enrolledCourses.Count > 0)
            {
                var courses = await _db.Courses
                    .Where(c => enrolledCourses.Contains(c.CourseCode))
                    .ToListAsync();
                foreach (var c in courses)
                {
                    if (c.CurrentEnrollment > 0) c.CurrentEnrollment--;
                }
            }

            _db.Students.Remove(existing);
            await _db.SaveChangesAsync();
            InvalidateCache(normalized);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete student {StudentId}.", studentId);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    private void InvalidateCache(string studentId)
    {
        var cacheKey = $"student_cache_{studentId.Trim().ToUpperInvariant()}";
        _cache.Remove(cacheKey);
    }

    internal static Student MapToDomain(StudentRecord r) =>
        new(r.StudentId, r.FullName, r.Email, r.Gpa, r.DepartmentId, r.EnrollmentDate);

    internal static StudentRecord MapToRecord(Student s) => new()
    {
        StudentId = s.StudentId,
        FullName = s.FullName,
        Email = s.Email,
        Gpa = s.Gpa,
        DepartmentId = s.DepartmentId,
        EnrollmentDate = s.EnrollmentDate
    };
}
