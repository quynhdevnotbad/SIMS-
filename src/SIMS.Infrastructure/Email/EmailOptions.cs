// SIMS.Infrastructure/Email/EmailOptions.cs
// Configuration options bound to the "Email" section (SMTP secrets belong in user-secrets or environment variables).

namespace SIMS.Infrastructure.Email;

public class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "no-reply@sims.edu.vn";
    public string FromName { get; set; } = "SIMS - Phòng Đào tạo";
    public string PublicBaseUrl { get; set; } = "http://localhost:5080";

    // Outbox background processing knobs
    public int BatchSize { get; set; } = 20;
    public int DelayBetweenEmailsMs { get; set; } = 150;
    public int PollIntervalSeconds { get; set; } = 5;
    public bool EnableBackgroundWorker { get; set; } = true;
    public string? DevOutputDirectory { get; set; }

    public bool IsSmtpConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(Username) &&
        !string.IsNullOrWhiteSpace(Password);
}
