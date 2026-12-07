// SIMS.Tests.Integration/Fixtures/FakeEmailSender.cs
// Thread-safe in-memory IEmailSender used by integration tests to verify email contents without sending real SMTP traffic.

using System.Collections.Concurrent;
using SIMS.Infrastructure.Email;

namespace SIMS.Tests.Integration.Fixtures;

public class FakeEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> SentMessages { get; } = new();
    public bool ShouldFail { get; set; }
    public string FailureMessage { get; set; } = "Simulated SMTP connection error";

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (ShouldFail)
            throw new InvalidOperationException(FailureMessage);

        SentMessages.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> Snapshot() => SentMessages.ToArray();
}
