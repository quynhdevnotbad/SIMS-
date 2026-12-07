// SIMS.Infrastructure/Persistence/Ef/EfCourseRepository.cs
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence.Ef;

public class EfCourseRepository : ICourseRepository
{
    private readonly SimsDbContext _db;
    private readonly ILogger<EfCourseRepository> _logger;

    public EfCourseRepository(SimsDbContext db, ILogger<EfCourseRepository> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Course?> GetByCodeAsync(string courseCode)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            return null;

        var normalized = courseCode.Trim().ToUpperInvariant();
        var record = await _db.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CourseCode == normalized);

        return record == null ? null : MapToDomain(record);
    }

    public async IAsyncEnumerable<Course> GetAllStreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = _db.Courses
            .AsNoTracking()
            .OrderBy(c => c.CourseCode)
            .AsAsyncEnumerable();

        await foreach (var record in query.WithCancellation(cancellationToken))
        {
            yield return MapToDomain(record);
        }
    }

    public Task<int> CountAsync()
    {
        return _db.Courses.AsNoTracking().CountAsync();
    }

    public async Task<bool> AddAsync(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);

        try
        {
            var record = MapToRecord(course);
            await _db.Courses.AddAsync(record);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to insert course {CourseCode}.", course.CourseCode);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> UpdateAsync(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);

        try
        {
            var normalized = course.CourseCode.Trim().ToUpperInvariant();
            var existing = await _db.Courses.FirstOrDefaultAsync(c => c.CourseCode == normalized);
            if (existing == null)
                return false;

            existing.Title = course.Title;
            existing.Credits = course.Credits;
            existing.DepartmentId = course.DepartmentId;
            existing.MaxCapacity = course.MaxCapacity;
            existing.CurrentEnrollment = course.CurrentEnrollment;

            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update course {CourseCode}.", course.CourseCode);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> DeleteAsync(string courseCode)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            return false;

        try
        {
            var normalized = courseCode.Trim().ToUpperInvariant();
            var existing = await _db.Courses.FirstOrDefaultAsync(c => c.CourseCode == normalized);
            if (existing == null)
                return false;

            _db.Courses.Remove(existing);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete course {CourseCode}.", courseCode);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    internal static Course MapToDomain(CourseRecord r)
    {
        var course = new Course(r.CourseCode, r.Title, r.Credits, r.DepartmentId, r.MaxCapacity);
        for (int i = 0; i < r.CurrentEnrollment && course.HasCapacity; i++)
        {
            course.IncrementEnrollment();
        }
        return course;
    }

    internal static CourseRecord MapToRecord(Course c) => new()
    {
        CourseCode = c.CourseCode,
        Title = c.Title,
        Credits = c.Credits,
        DepartmentId = c.DepartmentId,
        MaxCapacity = c.MaxCapacity,
        CurrentEnrollment = c.CurrentEnrollment
    };
}
