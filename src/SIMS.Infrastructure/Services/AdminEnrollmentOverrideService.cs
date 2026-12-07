// SIMS.Infrastructure/Services/AdminEnrollmentOverrideService.cs
// Executes an Admin-authorized enrollment override atomically, records a mandatory AuditLog entry (actor, timestamp, reason), and queues confirmation email.

using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class AdminEnrollmentOverrideService : IAdminEnrollmentOverrideService
{
    private readonly SimsDbContext _db;
    private readonly IClock _clock;
    private readonly IAuditLogService _auditLog;
    private readonly IEmailOutboxService _emailOutbox;

    public AdminEnrollmentOverrideService(
        SimsDbContext db,
        IClock clock,
        IAuditLogService auditLog,
        IEmailOutboxService emailOutbox)
    {
        _db = db;
        _clock = clock;
        _auditLog = auditLog;
        _emailOutbox = emailOutbox;
    }

    public async Task<AdminOverrideEnrollResult> EnrollWithOverrideAsync(
        string studentId,
        string courseCode,
        string overrideReason,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var reason = overrideReason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reason))
            return new AdminOverrideEnrollResult(false, "An override reason is required to bypass enrollment conditions.");
        if (reason.Length > 300)
            return new AdminOverrideEnrollResult(false, "Override reason cannot exceed 300 characters.");

        var sid = studentId?.Trim().ToUpperInvariant() ?? string.Empty;
        var code = courseCode?.Trim().ToUpperInvariant() ?? string.Empty;

        var student = await _db.Students.FirstOrDefaultAsync(s => s.StudentId == sid, cancellationToken);
        if (student == null)
            return new AdminOverrideEnrollResult(false, $"Student '{sid}' was not found.");

        var course = await _db.Courses.FirstOrDefaultAsync(c => c.CourseCode == code, cancellationToken);
        if (course == null)
            return new AdminOverrideEnrollResult(false, $"Course '{code}' was not found.");

        var alreadyEnrolled = await _db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.StudentId == sid && e.CourseCode == code, cancellationToken);
        if (alreadyEnrolled)
            return new AdminOverrideEnrollResult(false, $"Student '{sid}' is already enrolled in '{code}'.");

        var now = _clock.UtcNow;
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            _db.Enrollments.Add(new EnrollmentRecord
            {
                StudentId = sid,
                CourseCode = code,
                EnrolledAt = now,
                Status = "Enrolled"
            });

            course.CurrentEnrollment++;
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLog.RecordAsync(
                "AdminEnrollmentOverride",
                sid,
                student.FullName,
                code,
                course.Title,
                $"Admin {adminEmail} enrolled {sid} in {code} with condition override. Reason: {reason}");

            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(cancellationToken);
            return new AdminOverrideEnrollResult(false, $"Failed to complete override enrollment: {ex.Message}");
        }

        if (!string.IsNullOrWhiteSpace(student.Email))
        {
            var rendered = EmailTemplates.EnrollmentConfirmed(
                student.FullName,
                student.StudentId,
                course.CourseCode,
                course.Title,
                course.Credits,
                course.DepartmentId);

            await _emailOutbox.EnqueueAsync(student.Email, student.FullName, rendered, adminEmail, cancellationToken);
        }

        return new AdminOverrideEnrollResult(
            true,
            $"Enrolled {sid} in {code} with administrator override (reason recorded in Activity log).");
    }
}
