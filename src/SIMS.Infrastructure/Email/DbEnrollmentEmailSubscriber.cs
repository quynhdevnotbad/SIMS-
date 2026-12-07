// SIMS.Infrastructure/Email/DbEnrollmentEmailSubscriber.cs
// GoF Observer subscriber that enqueues a confirmation email into EmailOutbox whenever a student enrolls in a course.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Events;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Email;

public class DbEnrollmentEmailSubscriber : IEnrollmentEventSubscriber
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DbEnrollmentEmailSubscriber> _logger;

    public string SubscriberName => "Email Outbox Enrollment Confirmation Subscriber";

    public DbEnrollmentEmailSubscriber(
        IServiceScopeFactory scopeFactory,
        ILogger<DbEnrollmentEmailSubscriber> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task OnStudentEnrolledAsync(StudentEnrolledEvent evt, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(evt.StudentEmail))
                return;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();

            var course = await db.Courses.AsNoTracking()
                .FirstOrDefaultAsync(c => c.CourseCode == evt.CourseCode, cancellationToken);

            var rendered = EmailTemplates.EnrollmentConfirmed(
                evt.StudentName,
                evt.StudentId,
                evt.CourseCode,
                course?.Title ?? evt.CourseTitle,
                course?.Credits ?? 0,
                course?.DepartmentId ?? string.Empty);

            await outbox.EnqueueAsync(
                evt.StudentEmail,
                evt.StudentName,
                rendered,
                createdByEmail: "system-enrollment",
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to enqueue enrollment confirmation email for {StudentId}/{CourseCode}.",
                evt.StudentId,
                evt.CourseCode);
        }
    }
}
