// SIMS.Application/Events/EnrollmentEventHandlers.cs
// GoF Behavioural Pattern: Observer.
// Decouples enrollment business logic from side-effects (email notifications, audit logging).

using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Events;

namespace SIMS.Application.Events;

public class ChannelEnrollmentEventPublisher : IEnrollmentEventPublisher
{
    private readonly IEnumerable<IEnrollmentEventSubscriber> _subscribers;
    private readonly ILogger<ChannelEnrollmentEventPublisher> _logger;
    private readonly Channel<StudentEnrolledEvent> _channel;

    public ChannelEnrollmentEventPublisher(
        IEnumerable<IEnrollmentEventSubscriber> subscribers,
        ILogger<ChannelEnrollmentEventPublisher> logger)
    {
        _subscribers = subscribers;
        _logger = logger;
        _channel = Channel.CreateUnbounded<StudentEnrolledEvent>(new UnboundedChannelOptions
        {
            SingleWriter = false,
            SingleReader = true
        });

        // Start background dispatch loop
        _ = Task.Run(ProcessQueueAsync);
    }

    public async Task PublishAsync(StudentEnrolledEvent enrollmentEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentEvent);
        await _channel.Writer.WriteAsync(enrollmentEvent, cancellationToken);
        _logger.LogInformation("Enqueued StudentEnrolledEvent for Student '{StudentId}' -> Course '{CourseCode}'.",
            enrollmentEvent.StudentId, enrollmentEvent.CourseCode);
    }

    private async Task ProcessQueueAsync()
    {
        var reader = _channel.Reader;
        while (await reader.WaitToReadAsync())
        {
            while (reader.TryRead(out var evt))
            {
                foreach (var subscriber in _subscribers)
                {
                    try
                    {
                        await subscriber.OnStudentEnrolledAsync(evt);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error executing subscriber {SubscriberName} for student {StudentId}.",
                            subscriber.SubscriberName, evt.StudentId);
                    }
                }
            }
        }
    }
}

public class EnrollmentEmailSubscriber : IEnrollmentEventSubscriber
{
    private readonly ILogger<EnrollmentEmailSubscriber> _logger;

    public string SubscriberName => "Enrollment Email Notification Subscriber";

    public EnrollmentEmailSubscriber(ILogger<EnrollmentEmailSubscriber> logger)
    {
        _logger = logger;
    }

    public Task OnStudentEnrolledAsync(StudentEnrolledEvent evt, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[EMAIL DISPATCHED] To: {Email} | Subject: Enrollment Confirmation: {CourseTitle} ({CourseCode}) at {Time:u}",
            evt.StudentEmail, evt.CourseTitle, evt.CourseCode, evt.Timestamp);
        return Task.CompletedTask;
    }
}

public class EnrollmentAuditLogSubscriber : IEnrollmentEventSubscriber
{
    private readonly ILogger<EnrollmentAuditLogSubscriber> _logger;

    public string SubscriberName => "Enrollment Audit Compliance Subscriber";

    public EnrollmentAuditLogSubscriber(ILogger<EnrollmentAuditLogSubscriber> logger)
    {
        _logger = logger;
    }

    public Task OnStudentEnrolledAsync(StudentEnrolledEvent evt, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[AUDIT RECORD] Timestamp={Time:u} | Event=CourseEnrollment | StudentId={StudentId} | CourseCode={CourseCode}",
            evt.Timestamp, evt.StudentId, evt.CourseCode);
        return Task.CompletedTask;
    }
}
