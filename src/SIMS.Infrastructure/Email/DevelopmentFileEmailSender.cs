// SIMS.Infrastructure/Email/DevelopmentFileEmailSender.cs
// Local development fallback: writes HTML & plain-text email previews to disk without contacting any external SMTP server.

using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SIMS.Infrastructure.Email;

public class DevelopmentFileEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<DevelopmentFileEmailSender> _logger;

    public DevelopmentFileEmailSender(
        IOptions<EmailOptions> options,
        ILogger<DevelopmentFileEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SavePreviewAsync(EmailMessage message, string reason, CancellationToken cancellationToken = default)
    {
        var dir = string.IsNullOrWhiteSpace(_options.DevOutputDirectory)
            ? Path.Combine(Directory.GetCurrentDirectory(), "data", "dev-emails")
            : _options.DevOutputDirectory;

        Directory.CreateDirectory(dir);

        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
        var safeRecipient = SanitizeFileSegment(message.ToEmail);
        var safeCategory = SanitizeFileSegment(message.Category);
        var baseName = $"{timestamp}_{safeCategory}_{safeRecipient}";

        var htmlPath = Path.Combine(dir, $"{baseName}.html");
        var txtPath = Path.Combine(dir, $"{baseName}.txt");

        var header = $"To: {message.ToName} <{message.ToEmail}>\nSubject: {message.Subject}\nCategory: {message.Category}\nReason: {reason}\nUTC: {DateTime.UtcNow:O}\n---\n";
        await File.WriteAllTextAsync(txtPath, header + message.TextBody, Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(htmlPath, message.HtmlBody, Encoding.UTF8, cancellationToken);

        // Intentionally never log email body/credentials to ILogger
        _logger.LogInformation(
            "[DevEmailFallback] Saved {Category} email for {Recipient} ({Subject}) -> {HtmlPath} ({Reason})",
            message.Category,
            message.ToEmail,
            message.Subject,
            htmlPath,
            reason);
    }

    private static string SanitizeFileSegment(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "unknown";

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        }
        var cleaned = sb.ToString();
        return cleaned.Length > 48 ? cleaned[..48] : cleaned;
    }
}
