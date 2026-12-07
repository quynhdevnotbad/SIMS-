// SIMS.Domain/Abstractions/IEnrollmentEventPublisher.cs
// Observer Pattern: Subject interface for publishing enrollment domain events.

using SIMS.Domain.Events;

namespace SIMS.Domain.Abstractions;

public interface IEnrollmentEventPublisher
{
    Task PublishAsync(StudentEnrolledEvent enrollmentEvent, CancellationToken cancellationToken = default);
}

public interface IEnrollmentEventSubscriber
{
    string SubscriberName { get; }
    Task OnStudentEnrolledAsync(StudentEnrolledEvent enrollmentEvent, CancellationToken cancellationToken = default);
}
