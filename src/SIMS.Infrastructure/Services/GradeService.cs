// SIMS.Infrastructure/Services/GradeService.cs
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SIMS.Infrastructure.Grading;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class GradeService : IGradeService
{
    private readonly SimsDbContext _db;
    private readonly IMemoryCache _cache;

    public GradeService(SimsDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<GradeUpsertResult> UpsertGradeAsync(GradeUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.CourseCode))
        {
            return new GradeUpsertResult(false, false, "Student ID and course code are required.");
        }

        if (double.IsNaN(request.NumericScore) || double.IsInfinity(request.NumericScore) ||
            request.NumericScore < 0.0 || request.NumericScore > 100.0)
        {
            return new GradeUpsertResult(false, false, "Numeric score must be between 0 and 100.");
        }

        var sid = request.StudentId.Trim().ToUpperInvariant();
        var cid = request.CourseCode.Trim().ToUpperInvariant();
        var semester = string.IsNullOrWhiteSpace(request.Semester) ? "2026-S1" : request.Semester.Trim();

        var course = await _db.Courses.FirstOrDefaultAsync(c => c.CourseCode == cid);
        if (course == null)
        {
            return new GradeUpsertResult(false, false, $"Course '{cid}' was not found.");
        }

        // Strict server-side ownership enforcement for Teacher role
        if (!request.IsAdmin)
        {
            var tid = request.ActorTeacherId?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(tid) || !string.Equals(course.TeacherId, tid, StringComparison.OrdinalIgnoreCase))
            {
                return new GradeUpsertResult(false, true, "You can only record grades for courses assigned to you.");
            }
        }

        var student = await _db.Students.FirstOrDefaultAsync(s => s.StudentId == sid);
        if (student == null)
        {
            return new GradeUpsertResult(false, false, $"Student '{sid}' was not found.");
        }

        // Only allow grading when the student is enrolled in the course
        var isEnrolled = await _db.Enrollments.AnyAsync(e => e.StudentId == sid && e.CourseCode == cid);
        if (!isEnrolled)
        {
            return new GradeUpsertResult(false, false, $"Student '{sid}' is not enrolled in course '{cid}'.");
        }

        var eval = GradeScale.Evaluate(request.NumericScore);
        var now = DateTime.UtcNow;

        var existing = await _db.GradeRecords
            .FirstOrDefaultAsync(g => g.StudentId == sid && g.CourseCode == cid && g.Semester == semester);

        if (existing == null)
        {
            existing = new GradeRecord
            {
                StudentId = sid,
                CourseCode = cid,
                Semester = semester,
                NumericScore = Math.Round(request.NumericScore, 2),
                LetterGrade = eval.LetterGrade,
                GradePoints = eval.GradePoints,
                UpdatedByTeacherId = request.ActorTeacherId?.Trim().ToUpperInvariant() ?? "ADMIN",
                Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim(),
                UpdatedAtUtc = now
            };
            _db.GradeRecords.Add(existing);
        }
        else
        {
            existing.NumericScore = Math.Round(request.NumericScore, 2);
            existing.LetterGrade = eval.LetterGrade;
            existing.GradePoints = eval.GradePoints;
            existing.UpdatedByTeacherId = request.ActorTeacherId?.Trim().ToUpperInvariant() ?? "ADMIN";
            existing.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
            existing.UpdatedAtUtc = now;
        }

        await _db.SaveChangesAsync();

        // Recalculate weighted GPA from all student GradeRecords
        var studentGrades = await _db.GradeRecords
            .AsNoTracking()
            .Include(g => g.Course)
            .Where(g => g.StudentId == sid)
            .Select(g => new { g.GradePoints, g.Course.Credits })
            .ToListAsync();

        if (studentGrades.Count > 0)
        {
            var computedGpa = GradeScale.CalculateWeightedGpa(
                studentGrades.Select(x => (x.GradePoints, x.Credits)));
            student.Gpa = computedGpa;
        }

        _db.AuditLogs.Add(new AuditLogRecord
        {
            Timestamp = now,
            EventType = "GradeRecorded",
            StudentId = sid,
            StudentName = student.FullName,
            CourseCode = cid,
            CourseTitle = course.Title,
            Details = $"Recorded grade {existing.NumericScore:F1} ({existing.LetterGrade} / {existing.GradePoints:F1}) for {semester}."
        });

        await _db.SaveChangesAsync();

        // Invalidate CachingStudentRepository cache entry so fresh GPA is immediately visible
        _cache.Remove($"student_cache_{sid}");

        var dto = new GradeRecordDto(
            existing.Id,
            sid,
            student.FullName,
            cid,
            course.Title,
            course.Credits,
            existing.NumericScore,
            existing.LetterGrade,
            existing.GradePoints,
            existing.Semester,
            existing.UpdatedByTeacherId,
            existing.Remarks,
            existing.UpdatedAtUtc);

        return new GradeUpsertResult(
            true,
            false,
            $"Saved grade {existing.NumericScore:F1} ({existing.LetterGrade}) for {sid} in {cid} ({semester}).",
            dto);
    }

    public async Task<StudentTranscriptDto?> GetTranscriptAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return null;

        var sid = studentId.Trim().ToUpperInvariant();
        var student = await _db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.StudentId == sid);
        if (student == null)
            return null;

        var grades = await _db.GradeRecords
            .AsNoTracking()
            .Include(g => g.Course)
            .Where(g => g.StudentId == sid)
            .OrderByDescending(g => g.Semester)
            .ThenBy(g => g.CourseCode)
            .Select(g => new GradeRecordDto(
                g.Id,
                g.StudentId,
                student.FullName,
                g.CourseCode,
                g.Course.Title,
                g.Course.Credits,
                g.NumericScore,
                g.LetterGrade,
                g.GradePoints,
                g.Semester,
                g.UpdatedByTeacherId,
                g.Remarks,
                g.UpdatedAtUtc))
            .ToListAsync();

        var totalCredits = grades.Sum(g => g.Credits);
        var calculatedGpa = grades.Count > 0
            ? GradeScale.CalculateWeightedGpa(grades.Select(g => (g.GradePoints, g.Credits)))
            : student.Gpa;

        return new StudentTranscriptDto(
            student.StudentId,
            student.FullName,
            student.Email,
            student.DepartmentId,
            student.Gpa,
            calculatedGpa,
            totalCredits,
            grades);
    }

    public async Task<List<GradeRecordDto>> GetGradesForCourseAsync(string courseCode)
    {
        var cid = courseCode.Trim().ToUpperInvariant();
        return await _db.GradeRecords
            .AsNoTracking()
            .Include(g => g.Student)
            .Include(g => g.Course)
            .Where(g => g.CourseCode == cid)
            .OrderByDescending(g => g.Semester)
            .ThenBy(g => g.StudentId)
            .Select(g => new GradeRecordDto(
                g.Id,
                g.StudentId,
                g.Student.FullName,
                g.CourseCode,
                g.Course.Title,
                g.Course.Credits,
                g.NumericScore,
                g.LetterGrade,
                g.GradePoints,
                g.Semester,
                g.UpdatedByTeacherId,
                g.Remarks,
                g.UpdatedAtUtc))
            .ToListAsync();
    }

    public async Task<List<GradeRecordDto>> GetAllGradesAsync(string? semester = null, string? courseCode = null)
    {
        var query = _db.GradeRecords
            .AsNoTracking()
            .Include(g => g.Student)
            .Include(g => g.Course)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(semester))
        {
            var sem = semester.Trim();
            query = query.Where(g => g.Semester == sem);
        }

        if (!string.IsNullOrWhiteSpace(courseCode))
        {
            var cid = courseCode.Trim().ToUpperInvariant();
            query = query.Where(g => g.CourseCode == cid);
        }

        return await query
            .OrderByDescending(g => g.Semester)
            .ThenBy(g => g.CourseCode)
            .ThenBy(g => g.StudentId)
            .Select(g => new GradeRecordDto(
                g.Id,
                g.StudentId,
                g.Student.FullName,
                g.CourseCode,
                g.Course.Title,
                g.Course.Credits,
                g.NumericScore,
                g.LetterGrade,
                g.GradePoints,
                g.Semester,
                g.UpdatedByTeacherId,
                g.Remarks,
                g.UpdatedAtUtc))
            .ToListAsync();
    }

    public Task<List<string>> GetSemestersAsync()
    {
        return _db.GradeRecords
            .AsNoTracking()
            .Select(g => g.Semester)
            .Distinct()
            .OrderByDescending(s => s)
            .ToListAsync();
    }

    public async Task WriteGradesCsvAsync(
        Stream output,
        string? semester = null,
        string? courseCode = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.GradeRecords
            .AsNoTracking()
            .Include(g => g.Student)
            .Include(g => g.Course)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(semester))
        {
            var sem = semester.Trim();
            query = query.Where(g => g.Semester == sem);
        }

        if (!string.IsNullOrWhiteSpace(courseCode))
        {
            var cid = courseCode.Trim().ToUpperInvariant();
            query = query.Where(g => g.CourseCode == cid);
        }

        await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 4096, leaveOpen: true);
        await writer.WriteLineAsync("StudentId,StudentName,CourseCode,CourseTitle,Credits,Semester,NumericScore,LetterGrade,GradePoints,UpdatedByTeacherId,Remarks");

        var stream = query
            .OrderByDescending(g => g.Semester)
            .ThenBy(g => g.CourseCode)
            .ThenBy(g => g.StudentId)
            .AsAsyncEnumerable();

        await foreach (var g in stream.WithCancellation(cancellationToken))
        {
            var line = string.Join(",",
                EscapeCsv(g.StudentId),
                EscapeCsv(g.Student.FullName),
                EscapeCsv(g.CourseCode),
                EscapeCsv(g.Course.Title),
                g.Course.Credits,
                EscapeCsv(g.Semester),
                g.NumericScore.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                EscapeCsv(g.LetterGrade),
                g.GradePoints.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                EscapeCsv(g.UpdatedByTeacherId ?? string.Empty),
                EscapeCsv(g.Remarks ?? string.Empty));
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
}
