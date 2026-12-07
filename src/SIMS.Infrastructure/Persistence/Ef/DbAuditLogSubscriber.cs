// SIMS.Infrastructure/Persistence/Ef/DbAuditLogSubscriber.cs
// GoF Observer Subscriber persisting StudentEnrolledEvent records to the database AuditLogs table.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Events;

namespace SIMS.Infrastructure.Persistence.Ef;

public class DbAuditLogSubscriber : IEnrollmentEventSubscriber
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DbAuditLogSubscriber> _logger;

    public string SubscriberName => "Database Audit Log Persistence Subscriber";

    public DbAuditLogSubscriber(IServiceScopeFactory scopeFactory, ILogger<DbAuditLogSubscriber> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task OnStudentEnrolledAsync(StudentEnrolledEvent evt, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

            db.AuditLogs.Add(new AuditLogRecord
            {
                Timestamp = evt.Timestamp,
                EventType = "CourseEnrollment",
                StudentId = evt.StudentId,
                StudentName = evt.StudentName,
                CourseCode = evt.CourseCode,
                CourseTitle = evt.CourseTitle,
                Details = $"Student {evt.StudentId} ({evt.StudentName}) enrolled in {evt.CourseCode} ({evt.CourseTitle}). Confirmation queued for {evt.StudentEmail}."
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist AuditLogRecord for {StudentId} -> {CourseCode}.",
                evt.StudentId, evt.CourseCode);
        }
    }
}
