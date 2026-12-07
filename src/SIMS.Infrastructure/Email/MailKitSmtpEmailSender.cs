// SIMS.Infrastructure/Email/MailKitSmtpEmailSender.cs
// Production SMTP delivery via MailKit with STARTTLS, demo-domain guard (.local never leaves the machine), and dev file fallback.

using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace SIMS.Infrastructure.Email;

public class MailKitSmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly DevelopmentFileEmailSender _devFallback;
    private readonly ILogger<MailKitSmtpEmailSender> _logger;

    public MailKitSmtpEmailSender(
        IOptions<EmailOptions> options,
        DevelopmentFileEmailSender devFallback,
        ILogger<MailKitSmtpEmailSender> logger)
    {
        _options = options.Value;
        _devFallback = devFallback;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (IsDemoOrLocalDomain(message.ToEmail))
        {
            await _devFallback.SavePreviewAsync(message, "Local/demo domain skipped SMTP", cancellationToken);
            return;
        }

        if (!_options.IsSmtpConfigured)
        {
            await _devFallback.SavePreviewAsync(message, "SMTP credentials not configured", cancellationToken);
            return;
        }

        var mime = new MimeMessage();
        var fromAddress = string.IsNullOrWhiteSpace(_options.FromAddress) ? _options.Username : _options.FromAddress;
        mime.From.Add(new MailboxAddress(_options.FromName, fromAddress));
        mime.To.Add(new MailboxAddress(message.ToName ?? message.ToEmail, message.ToEmail));
        mime.Subject = message.Subject;

        var builder = new BodyBuilder
        {
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody
        };
        mime.Body = builder.ToMessageBody();

        using var client = new SmtpClient();
        var secureSocket = _options.UseStartTls
            ? SecureSocketOptions.StartTls
            : SecureSocketOptions.Auto;

        await client.ConnectAsync(_options.Host, _options.Port, secureSocket, cancellationToken);
        await client.AuthenticateAsync(_options.Username, _options.Password, cancellationToken);
        await client.SendAsync(new MailKit.SendRequest(mime), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);

        _logger.LogInformation(
            "Sent {Category} email via SMTP ({Host}:{Port}) to {Recipient} ({Subject}).",
            message.Category,
            _options.Host,
            _options.Port,
            message.ToEmail,
            message.Subject);
    }

    public static bool IsDemoOrLocalDomain(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return true;

        var at = email.LastIndexOf('@');
        if (at < 0 || at == email.Length - 1)
            return true;

        var domain = email[(at + 1)..].Trim().ToLowerInvariant();
        return domain.EndsWith(".local", StringComparison.Ordinal) ||
               domain.EndsWith(".invalid", StringComparison.Ordinal) ||
               domain.EndsWith(".test", StringComparison.Ordinal) ||
               domain.EndsWith(".example", StringComparison.Ordinal) ||
               domain == "example.com" ||
               domain == "localhost";
    }
}
