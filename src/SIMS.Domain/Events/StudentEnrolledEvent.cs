// SIMS.Domain/Events/StudentEnrolledEvent.cs
// Domain event encapsulating student course enrollment facts.

namespace SIMS.Domain.Events;

public sealed record StudentEnrolledEvent(
    string StudentId,
    string StudentName,
    string StudentEmail,
    string CourseCode,
    string CourseTitle,
    DateTime Timestamp
);
