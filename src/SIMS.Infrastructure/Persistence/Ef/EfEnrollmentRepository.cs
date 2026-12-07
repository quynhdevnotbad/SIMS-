// SIMS.Infrastructure/Persistence/Ef/EfEnrollmentRepository.cs
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence.Ef;

public class EfEnrollmentRepository : IEnrollmentRepository
{
    private readonly SimsDbContext _db;
    private readonly ILogger<EfEnrollmentRepository> _logger;

    public EfEnrollmentRepository(SimsDbContext db, ILogger<EfEnrollmentRepository> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Enrollment?> GetAsync(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId) || string.IsNullOrWhiteSpace(courseCode))
            return null;

        var sid = studentId.Trim().ToUpperInvariant();
        var cid = courseCode.Trim().ToUpperInvariant();

        var record = await _db.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.StudentId == sid && e.CourseCode == cid);

        return record == null ? null : MapToDomain(record);
    }

    public async IAsyncEnumerable<Enrollment> GetByStudentStreamAsync(
        string studentId,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var sid = studentId.Trim().ToUpperInvariant();
        var query = _db.Enrollments
            .AsNoTracking()
            .Where(e => e.StudentId == sid)
            .OrderByDescending(e => e.EnrolledAt)
            .AsAsyncEnumerable();

        await foreach (var record in query.WithCancellation(cancellationToken))
        {
            yield return MapToDomain(record);
        }
    }

    public async IAsyncEnumerable<Enrollment> GetByCourseStreamAsync(
        string courseCode,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var cid = courseCode.Trim().ToUpperInvariant();
        var query = _db.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseCode == cid)
            .OrderByDescending(e => e.EnrolledAt)
            .AsAsyncEnumerable();

        await foreach (var record in query.WithCancellation(cancellationToken))
        {
            yield return MapToDomain(record);
        }
    }

    public async IAsyncEnumerable<Enrollment> GetAllStreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = _db.Enrollments
            .AsNoTracking()
            .OrderByDescending(e => e.EnrolledAt)
            .AsAsyncEnumerable();

        await foreach (var record in query.WithCancellation(cancellationToken))
        {
            yield return MapToDomain(record);
        }
    }

    public Task<int> CountByCourseAsync(string courseCode)
    {
        var cid = courseCode.Trim().ToUpperInvariant();
        return _db.Enrollments.AsNoTracking().CountAsync(e => e.CourseCode == cid);
    }

    public async Task<bool> AddAsync(Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        try
        {
            var record = new EnrollmentRecord
            {
                StudentId = enrollment.StudentId,
                CourseCode = enrollment.CourseCode,
                EnrolledAt = enrollment.EnrolledAt,
                Status = enrollment.Status
            };
            await _db.Enrollments.AddAsync(record);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to insert enrollment {StudentId} -> {CourseCode}.",
                enrollment.StudentId, enrollment.CourseCode);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> RemoveAsync(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId) || string.IsNullOrWhiteSpace(courseCode))
            return false;

        try
        {
            var sid = studentId.Trim().ToUpperInvariant();
            var cid = courseCode.Trim().ToUpperInvariant();
            var existing = await _db.Enrollments
                .FirstOrDefaultAsync(e => e.StudentId == sid && e.CourseCode == cid);

            if (existing == null)
                return false;

            _db.Enrollments.Remove(existing);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove enrollment {StudentId} -> {CourseCode}.", studentId, courseCode);
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    internal static Enrollment MapToDomain(EnrollmentRecord r)
    {
        var enrollment = new Enrollment(r.StudentId, r.CourseCode);
        // Preserve persisted timestamp and status via non-public setters
        typeof(Enrollment).GetProperty(nameof(Enrollment.EnrolledAt))?.SetValue(enrollment, r.EnrolledAt);
        typeof(Enrollment).GetProperty(nameof(Enrollment.Status))?.SetValue(enrollment, r.Status);
        return enrollment;
    }
}
