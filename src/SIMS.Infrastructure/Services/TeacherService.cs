// SIMS.Infrastructure/Services/TeacherService.cs
using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class TeacherService : ITeacherService
{
    private readonly SimsDbContext _db;

    public TeacherService(SimsDbContext db)
    {
        _db = db;
    }

    public Task<List<TeacherRecord>> GetAllAsync()
    {
        return _db.Teachers
            .AsNoTracking()
            .Include(t => t.Courses)
            .OrderBy(t => t.TeacherId)
            .ToListAsync();
    }

    public async Task<TeacherRecord?> GetByTeacherIdAsync(string teacherId)
    {
        if (string.IsNullOrWhiteSpace(teacherId))
            return null;

        var normalized = teacherId.Trim().ToUpperInvariant();
        return await _db.Teachers
            .AsNoTracking()
            .Include(t => t.Courses)
            .FirstOrDefaultAsync(t => t.TeacherId == normalized);
    }

    public Task<int> CountAsync()
    {
        return _db.Teachers.AsNoTracking().CountAsync();
    }

    public async Task<(bool Success, string? Error, TeacherRecord? Teacher)> CreateAsync(
        string? teacherId,
        string fullName,
        string email,
        string departmentId)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return (false, "Full name is required.", null);
        if (string.IsNullOrWhiteSpace(email))
            return (false, "Email is required.", null);

        var normalizedId = string.IsNullOrWhiteSpace(teacherId)
            ? await GenerateNextTeacherIdAsync()
            : teacherId.Trim().ToUpperInvariant();

        if (await _db.Teachers.AnyAsync(t => t.TeacherId == normalizedId))
            return (false, $"Teacher ID '{normalizedId}' already exists.", null);

        var record = new TeacherRecord
        {
            TeacherId = normalizedId,
            FullName = fullName.Trim(),
            Email = email.Trim(),
            DepartmentId = string.IsNullOrWhiteSpace(departmentId) ? "DEP-CS" : departmentId.Trim().ToUpperInvariant(),
            HireDate = DateTime.UtcNow
        };

        _db.Teachers.Add(record);
        await _db.SaveChangesAsync();
        return (true, null, record);
    }

    public async Task<(bool Success, string? Error)> UpdateAsync(
        string teacherId,
        string fullName,
        string email,
        string departmentId)
    {
        var normalized = teacherId.Trim().ToUpperInvariant();
        var existing = await _db.Teachers.FirstOrDefaultAsync(t => t.TeacherId == normalized);
        if (existing == null)
            return (false, $"Teacher '{normalized}' was not found.");

        existing.FullName = fullName.Trim();
        existing.Email = email.Trim();
        existing.DepartmentId = string.IsNullOrWhiteSpace(departmentId) ? existing.DepartmentId : departmentId.Trim().ToUpperInvariant();

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> DeleteAsync(string teacherId)
    {
        var normalized = teacherId.Trim().ToUpperInvariant();
        var existing = await _db.Teachers.FirstOrDefaultAsync(t => t.TeacherId == normalized);
        if (existing == null)
            return (false, $"Teacher '{normalized}' was not found.");

        var assignedCourses = await _db.Courses.AsNoTracking().CountAsync(c => c.TeacherId == normalized);
        if (assignedCourses > 0)
        {
            return (false, $"Cannot delete teacher '{normalized}' ({existing.FullName}) because they are currently assigned to {assignedCourses} course(s). Reassign those courses first.");
        }

        _db.Teachers.Remove(existing);
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public Task<List<CourseRecord>> GetCoursesByTeacherAsync(string teacherId)
    {
        var normalized = teacherId.Trim().ToUpperInvariant();
        return _db.Courses
            .AsNoTracking()
            .Where(c => c.TeacherId == normalized)
            .OrderBy(c => c.CourseCode)
            .ToListAsync();
    }

    public async Task<Dictionary<string, TeacherRecord>> GetCourseTeacherMapAsync()
    {
        var courses = await _db.Courses
            .AsNoTracking()
            .Include(c => c.Teacher)
            .Where(c => c.Teacher != null)
            .ToListAsync();

        return courses.ToDictionary(c => c.CourseCode, c => c.Teacher!, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> AssignTeacherToCourseAsync(string courseCode, string? teacherId)
    {
        var code = courseCode.Trim().ToUpperInvariant();
        var course = await _db.Courses.FirstOrDefaultAsync(c => c.CourseCode == code);
        if (course == null)
            return false;

        if (string.IsNullOrWhiteSpace(teacherId))
        {
            course.TeacherId = null;
        }
        else
        {
            var tid = teacherId.Trim().ToUpperInvariant();
            if (!await _db.Teachers.AnyAsync(t => t.TeacherId == tid))
                return false;
            course.TeacherId = tid;
        }

        await _db.SaveChangesAsync();
        return true;
    }

    public Task<bool> TeachesCourseAsync(string teacherId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(teacherId) || string.IsNullOrWhiteSpace(courseCode))
            return Task.FromResult(false);

        var tid = teacherId.Trim().ToUpperInvariant();
        var code = courseCode.Trim().ToUpperInvariant();
        return _db.Courses.AsNoTracking().AnyAsync(c => c.CourseCode == code && c.TeacherId == tid);
    }

    public async Task<List<TeacherCourseEnrollmentDto>> GetEnrolledStudentsForTeacherAsync(
        string teacherId,
        string? courseCodeFilter = null)
    {
        if (string.IsNullOrWhiteSpace(teacherId))
            return new List<TeacherCourseEnrollmentDto>();

        var tid = teacherId.Trim().ToUpperInvariant();
        var query = _db.Enrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Course)
            .Where(e => e.Course.TeacherId == tid);

        if (!string.IsNullOrWhiteSpace(courseCodeFilter))
        {
            var cf = courseCodeFilter.Trim().ToUpperInvariant();
            query = query.Where(e => e.CourseCode == cf);
        }

        return await query
            .OrderBy(e => e.CourseCode)
            .ThenBy(e => e.StudentId)
            .Select(e => new TeacherCourseEnrollmentDto(
                e.StudentId,
                e.Student.FullName,
                e.Student.Email,
                e.Student.DepartmentId,
                e.Student.Gpa,
                e.CourseCode,
                e.Course.Title,
                e.EnrolledAt))
            .ToListAsync();
    }

    public async Task<List<TeacherCourseEnrollmentDto>> GetEnrolledStudentsForCourseAsync(string courseCode)
    {
        var code = courseCode.Trim().ToUpperInvariant();
        return await _db.Enrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Course)
            .Where(e => e.CourseCode == code)
            .OrderBy(e => e.StudentId)
            .Select(e => new TeacherCourseEnrollmentDto(
                e.StudentId,
                e.Student.FullName,
                e.Student.Email,
                e.Student.DepartmentId,
                e.Student.Gpa,
                e.CourseCode,
                e.Course.Title,
                e.EnrolledAt))
            .ToListAsync();
    }

    public Task<bool> IsStudentEnrolledWithTeacherAsync(string teacherId, string studentId)
    {
        if (string.IsNullOrWhiteSpace(teacherId) || string.IsNullOrWhiteSpace(studentId))
            return Task.FromResult(false);

        var tid = teacherId.Trim().ToUpperInvariant();
        var sid = studentId.Trim().ToUpperInvariant();
        return _db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.StudentId == sid && e.Course.TeacherId == tid);
    }

    public async Task WriteCourseRosterCsvAsync(
        Stream output,
        string courseCode,
        CancellationToken cancellationToken = default)
    {
        var code = courseCode.Trim().ToUpperInvariant();
        var query = _db.Enrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Course)
            .Where(e => e.CourseCode == code)
            .OrderBy(e => e.StudentId)
            .AsAsyncEnumerable();

        await using var writer = new StreamWriter(output, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true);
        await writer.WriteLineAsync("StudentId,FullName,Email,DepartmentId,Gpa,CourseCode,CourseTitle,EnrolledAtUtc");

        await foreach (var e in query.WithCancellation(cancellationToken))
        {
            var line = string.Join(",",
                EscapeCsv(e.StudentId),
                EscapeCsv(e.Student.FullName),
                EscapeCsv(e.Student.Email),
                EscapeCsv(e.Student.DepartmentId),
                e.Student.Gpa.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                EscapeCsv(e.CourseCode),
                EscapeCsv(e.Course.Title),
                e.EnrolledAt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            await writer.WriteLineAsync(line);
        }

        await writer.FlushAsync(cancellationToken);
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    private async Task<string> GenerateNextTeacherIdAsync()
    {
        var existingIds = await _db.Teachers
            .AsNoTracking()
            .Select(t => t.TeacherId)
            .ToListAsync();

        var next = existingIds.Count + 1;
        string candidate;
        do
        {
            candidate = $"TCH-{next:D3}";
            next++;
        } while (existingIds.Contains(candidate, StringComparer.OrdinalIgnoreCase));

        return candidate;
    }
}
