// SIMS.Infrastructure/Services/AnnouncementService.cs
// EF Core backed recipient resolution and batched EmailOutbox queueing for school-wide announcements.

using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class AnnouncementService : IAnnouncementService
{
    private readonly SimsDbContext _db;
    private readonly IEmailOutboxService _outbox;
    private readonly IAuditLogService _auditLog;

    public AnnouncementService(
        SimsDbContext db,
        IEmailOutboxService outbox,
        IAuditLogService auditLog)
    {
        _db = db;
        _outbox = outbox;
        _auditLog = auditLog;
    }

    public async Task<AnnouncementPreviewDto> PreviewAsync(
        string targetType,
        string? targetValue,
        CancellationToken cancellationToken = default)
    {
        var (ok, error, label, recipients) = await ResolveRecipientsAsync(targetType, targetValue, cancellationToken);
        if (!ok)
        {
            return new AnnouncementPreviewDto(false, error, targetType, targetValue, label, 0, []);
        }

        return new AnnouncementPreviewDto(
            true,
            null,
            targetType,
            targetValue,
            label,
            recipients.Count,
            recipients.Take(10).ToList());
    }

    public async Task<AnnouncementSendResult> SendAsync(
        string targetType,
        string? targetValue,
        string subject,
        string body,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var cleanSubject = subject?.Trim() ?? string.Empty;
        var cleanBody = body?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanSubject))
            return new AnnouncementSendResult(false, 0, string.Empty, "Subject is required.");
        if (string.IsNullOrWhiteSpace(cleanBody))
            return new AnnouncementSendResult(false, 0, string.Empty, "Message body is required.");

        var (ok, error, label, recipients) = await ResolveRecipientsAsync(targetType, targetValue, cancellationToken);
        if (!ok)
            return new AnnouncementSendResult(false, 0, label, error);

        if (recipients.Count == 0)
            return new AnnouncementSendResult(false, 0, label, "No recipients matched the selected target group.");

        var senderLabel = $"Phòng Đào tạo SIMS ({adminEmail})";
        var items = recipients.Select(r => new EmailOutboxEnqueueItem(
            r.Email,
            r.FullName,
            EmailTemplates.SchoolAnnouncement(r.FullName, cleanSubject, cleanBody, senderLabel),
            adminEmail));

        var queued = await _outbox.EnqueueBatchAsync(items, cancellationToken);

        await _auditLog.RecordAsync(
            "BulkAnnouncement",
            "ANNOUNCEMENT",
            label,
            targetType,
            cleanSubject.Length > 100 ? cleanSubject[..100] : cleanSubject,
            $"Admin {adminEmail} queued bulk announcement '{cleanSubject}' to {queued} recipient(s) in group '{label}'.");

        return new AnnouncementSendResult(true, queued, label);
    }

    private async Task<(bool Ok, string? Error, string TargetLabel, List<AnnouncementRecipientDto> Recipients)> ResolveRecipientsAsync(
        string targetType,
        string? targetValue,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, AnnouncementRecipientDto>(StringComparer.OrdinalIgnoreCase);

        void Add(string? email, string fullName, string id)
        {
            var e = email?.Trim();
            if (string.IsNullOrWhiteSpace(e) || !e.Contains('@'))
                return;
            map.TryAdd(e, new AnnouncementRecipientDto(e, fullName, id));
        }

        switch (targetType?.Trim())
        {
            case AnnouncementTargetTypes.AllStudents:
            {
                var students = await _db.Students.AsNoTracking()
                    .OrderBy(s => s.StudentId)
                    .Select(s => new { s.Email, s.FullName, s.StudentId })
                    .ToListAsync(cancellationToken);
                foreach (var s in students)
                    Add(s.Email, s.FullName, s.StudentId);
                return (true, null, "Tất cả sinh viên", map.Values.ToList());
            }

            case AnnouncementTargetTypes.AllTeachers:
            {
                var teachers = await _db.Teachers.AsNoTracking()
                    .OrderBy(t => t.TeacherId)
                    .Select(t => new { t.Email, t.FullName, t.TeacherId })
                    .ToListAsync(cancellationToken);
                foreach (var t in teachers)
                    Add(t.Email, t.FullName, t.TeacherId);
                return (true, null, "Tất cả giảng viên", map.Values.ToList());
            }

            case AnnouncementTargetTypes.Department:
            {
                var deptId = targetValue?.Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(deptId))
                    return (false, "Please select a Department.", string.Empty, []);

                var dept = await _db.Departments.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.DepartmentId == deptId, cancellationToken);
                if (dept == null)
                    return (false, $"Department '{deptId}' was not found.", string.Empty, []);

                var students = await _db.Students.AsNoTracking()
                    .Where(s => s.DepartmentId == deptId)
                    .OrderBy(s => s.StudentId)
                    .Select(s => new { s.Email, s.FullName, s.StudentId })
                    .ToListAsync(cancellationToken);
                foreach (var s in students)
                    Add(s.Email, s.FullName, s.StudentId);

                var teachers = await _db.Teachers.AsNoTracking()
                    .Where(t => t.DepartmentId == deptId)
                    .OrderBy(t => t.TeacherId)
                    .Select(t => new { t.Email, t.FullName, t.TeacherId })
                    .ToListAsync(cancellationToken);
                foreach (var t in teachers)
                    Add(t.Email, t.FullName, t.TeacherId);

                return (true, null, $"Khoa {dept.DepartmentId} - {dept.Name}", map.Values.ToList());
            }

            case AnnouncementTargetTypes.Course:
            {
                var code = targetValue?.Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(code))
                    return (false, "Please select a Course.", string.Empty, []);

                var course = await _db.Courses.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CourseCode == code, cancellationToken);
                if (course == null)
                    return (false, $"Course '{code}' was not found.", string.Empty, []);

                var enrolledStudents = await _db.Enrollments.AsNoTracking()
                    .Where(e => e.CourseCode == code)
                    .Include(e => e.Student)
                    .OrderBy(e => e.StudentId)
                    .Select(e => new { e.Student.Email, e.Student.FullName, e.Student.StudentId })
                    .ToListAsync(cancellationToken);
                foreach (var s in enrolledStudents)
                    Add(s.Email, s.FullName, s.StudentId);

                return (true, null, $"Khóa học {course.CourseCode} - {course.Title}", map.Values.ToList());
            }

            case AnnouncementTargetTypes.SingleStudent:
            {
                var sid = targetValue?.Trim();
                if (string.IsNullOrWhiteSpace(sid))
                    return (false, "Please select a Student.", string.Empty, []);

                var student = await _db.Students.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.StudentId.ToLower() == sid.ToLower(), cancellationToken);
                if (student == null)
                    return (false, $"Student '{sid}' was not found.", string.Empty, []);

                Add(student.Email, student.FullName, student.StudentId);
                return (true, null, $"Sinh viên {student.StudentId} - {student.FullName}", map.Values.ToList());
            }

            default:
                return (false, "Invalid announcement recipient group.", string.Empty, []);
        }
    }
}
