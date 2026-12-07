// SIMS.Infrastructure/Services/EnrollmentDropService.cs
using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class EnrollmentDropService : IEnrollmentDropService
{
    private readonly SimsDbContext _db;

    public EnrollmentDropService(SimsDbContext db)
    {
        _db = db;
    }

    public async Task<(bool Success, string Message)> DropEnrollmentAsync(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId) || string.IsNullOrWhiteSpace(courseCode))
            return (false, "Student ID and course code are required.");

        var sid = studentId.Trim().ToUpperInvariant();
        var cid = courseCode.Trim().ToUpperInvariant();

        var enrollment = await _db.Enrollments
            .Include(e => e.Student)
            .Include(e => e.Course)
            .FirstOrDefaultAsync(e => e.StudentId == sid && e.CourseCode == cid);

        if (enrollment == null)
            return (false, $"No enrollment found for {sid} in {cid}.");

        var studentName = enrollment.Student.FullName;
        var courseTitle = enrollment.Course.Title;

        _db.Enrollments.Remove(enrollment);
        if (enrollment.Course.CurrentEnrollment > 0)
        {
            enrollment.Course.CurrentEnrollment -= 1;
        }

        _db.AuditLogs.Add(new AuditLogRecord
        {
            Timestamp = DateTime.UtcNow,
            EventType = "CourseDrop",
            StudentId = sid,
            StudentName = studentName,
            CourseCode = cid,
            CourseTitle = courseTitle,
            Details = $"Dropped enrollment: {sid} removed from {cid}."
        });

        await _db.SaveChangesAsync();
        return (true, $"Dropped {cid} ({courseTitle}) for {sid}.");
    }
}
