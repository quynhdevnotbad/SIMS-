// SIMS.Infrastructure/Email/IEmailSender.cs
// Clean Infrastructure abstraction for email delivery (MailKit SMTP in production, file/log fallback in dev, Fake in tests).

namespace SIMS.Infrastructure.Email;

public record EmailMessage(
    string ToEmail,
    string? ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    string Category = "General");

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
