// SIMS.Infrastructure/Email/EmailOutboxService.cs
// EF Core backed Outbox queue with batching, retry/backoff, and Admin retry support.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;

namespace SIMS.Infrastructure.Email;

public class EmailOutboxService : IEmailOutboxService
{
    private readonly SimsDbContext _db;
    private readonly IEmailSender _sender;
    private readonly IAuditLogService _auditLogService;
    private readonly EmailOptions _options;
    private readonly ILogger<EmailOutboxService> _logger;

    public EmailOutboxService(
        SimsDbContext db,
        IEmailSender sender,
        IAuditLogService auditLogService,
        IOptions<EmailOptions> options,
        ILogger<EmailOutboxService> logger)
    {
        _db = db;
        _sender = sender;
        _auditLogService = auditLogService;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> EnqueueAsync(
        string recipientEmail,
        string? recipientName,
        RenderedEmail email,
        string? createdByEmail = null,
        CancellationToken cancellationToken = default)
    {
        var record = new EmailOutboxRecord
        {
            RecipientEmail = recipientEmail.Trim(),
            RecipientName = recipientName?.Trim(),
            Subject = email.Subject,
            HtmlBody = email.HtmlBody,
            TextBody = email.TextBody,
            Category = email.Category,
            Status = "Pending",
            AttemptCount = 0,
            MaxAttempts = 3,
            CreatedAtUtc = DateTime.UtcNow,
            NextAttemptAtUtc = DateTime.UtcNow,
            CreatedByEmail = createdByEmail
        };

        _db.EmailOutbox.Add(record);
        await _db.SaveChangesAsync(cancellationToken);
        return record.Id;
    }

    public async Task<int> EnqueueBatchAsync(
        IEnumerable<EmailOutboxEnqueueItem> items,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var records = items
            .Where(i => !string.IsNullOrWhiteSpace(i.RecipientEmail))
            .Select(i => new EmailOutboxRecord
            {
                RecipientEmail = i.RecipientEmail.Trim(),
                RecipientName = i.RecipientName?.Trim(),
                Subject = i.Email.Subject,
                HtmlBody = i.Email.HtmlBody,
                TextBody = i.Email.TextBody,
                Category = i.Email.Category,
                Status = "Pending",
                AttemptCount = 0,
                MaxAttempts = 3,
                CreatedAtUtc = now,
                NextAttemptAtUtc = now,
                CreatedByEmail = i.CreatedByEmail
            })
            .ToList();

        if (records.Count == 0)
            return 0;

        _db.EmailOutbox.AddRange(records);
        await _db.SaveChangesAsync(cancellationToken);
        return records.Count;
    }

    public async Task<PagedResult<EmailOutboxDto>> GetPagedAsync(
        string? status = null,
        string? category = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = pageSize is 20 or 50 or 100 ? pageSize : 20;

        var query = _db.EmailOutbox.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var s = status.Trim();
            query = query.Where(e => e.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var c = category.Trim();
            query = query.Where(e => e.Category == c);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.RecipientEmail.ToLower().Contains(q) ||
                (e.RecipientName != null && e.RecipientName.ToLower().Contains(q)) ||
                e.Subject.ToLower().Contains(q));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EmailOutboxDto(
                e.Id,
                e.RecipientEmail,
                e.RecipientName,
                e.Subject,
                e.Category,
                e.Status,
                e.AttemptCount,
                e.MaxAttempts,
                e.LastError,
                e.CreatedAtUtc,
                e.SentAtUtc,
                e.CreatedByEmail))
            .ToListAsync(cancellationToken);

        return new PagedResult<EmailOutboxDto>(items, totalCount, page, pageSize);
    }

    public async Task<EmailOutboxCountsDto> GetCountsAsync(CancellationToken cancellationToken = default)
    {
        var grouped = await _db.EmailOutbox
            .AsNoTracking()
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(string s) => grouped.FirstOrDefault(x => x.Status == s)?.Count ?? 0;
        var pending = CountOf("Pending");
        var sent = CountOf("Sent");
        var failed = CountOf("Failed");
        return new EmailOutboxCountsDto(pending + sent + failed, pending, sent, failed);
    }

    public async Task<(bool Success, string Message)> RetryAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var record = await _db.EmailOutbox.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (record == null)
            return (false, $"Email #{id} was not found.");

        record.Status = "Pending";
        record.AttemptCount = 0;
        record.LastError = null;
        record.NextAttemptAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogService.RecordAsync(
            "EmailRetryQueued",
            "SYSTEM",
            record.RecipientEmail,
            record.Category,
            $"Email #{record.Id}",
            $"Admin {adminEmail} re-queued failed email #{record.Id} to {record.RecipientEmail}.");

        return (true, $"Re-queued email #{record.Id} ({record.RecipientEmail}) for delivery.");
    }

    public async Task<(bool Success, string Message)> SendSingleNowAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var item = await _db.EmailOutbox.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (item == null)
            return (false, $"Email #{id} was not found.");

        item.AttemptCount++;
        try
        {
            await _sender.SendAsync(new EmailMessage(
                item.RecipientEmail,
                item.RecipientName,
                item.Subject,
                item.HtmlBody,
                item.TextBody,
                item.Category), cancellationToken);

            item.Status = "Sent";
            item.SentAtUtc = DateTime.UtcNow;
            item.LastError = null;
            item.NextAttemptAtUtc = null;
            await _db.SaveChangesAsync(cancellationToken);
            return (true, $"Sent email #{item.Id} to {item.RecipientEmail}.");
        }
        catch (Exception ex)
        {
            var err = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            item.LastError = err;
            item.Status = item.AttemptCount >= item.MaxAttempts ? "Failed" : "Pending";
            item.NextAttemptAtUtc = item.Status == "Pending" ? DateTime.UtcNow.AddSeconds(30) : null;
            await _db.SaveChangesAsync(cancellationToken);
            return (false, $"Failed to send email #{item.Id} ({item.RecipientEmail}): {err}");
        }
    }

    public async Task<int> ClearPendingDemoEmailsAsync(
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var deleted = await _db.EmailOutbox
            .Where(e => e.Status == "Pending" &&
                (e.RecipientEmail.ToLower().EndsWith(".local") ||
                 e.RecipientEmail.ToLower().EndsWith(".test") ||
                 e.RecipientEmail.ToLower().EndsWith(".invalid") ||
                 e.RecipientEmail.ToLower().EndsWith(".example") ||
                 e.RecipientEmail.ToLower().EndsWith("@example.com") ||
                 e.RecipientEmail.ToLower().EndsWith("@localhost")))
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted > 0)
        {
            await _auditLogService.RecordAsync(
                "EmailDemoQueueCleared",
                "SYSTEM",
                "EmailOutbox",
                "Maintenance",
                "DemoCleanup",
                $"Admin {adminEmail} cleared {deleted} pending demo/local email(s) from EmailOutbox.");
        }

        return deleted;
    }

    public async Task<int> ProcessPendingBatchAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var batchSize = Math.Clamp(_options.BatchSize, 1, 100);

        var pending = await _db.EmailOutbox
            .Where(e => e.Status == "Pending" && (e.NextAttemptAtUtc == null || e.NextAttemptAtUtc <= now))
            .OrderBy(e => e.CreatedAtUtc)
            .ThenBy(e => e.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
            return 0;

        int processed = 0;
        foreach (var item in pending)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            item.AttemptCount++;
            try
            {
                await _sender.SendAsync(new EmailMessage(
                    item.RecipientEmail,
                    item.RecipientName,
                    item.Subject,
                    item.HtmlBody,
                    item.TextBody,
                    item.Category), cancellationToken);

                item.Status = "Sent";
                item.SentAtUtc = DateTime.UtcNow;
                item.LastError = null;
                item.NextAttemptAtUtc = null;
            }
            catch (Exception ex)
            {
                var err = ex.Message;
                if (err.Length > 500)
                    err = err[..500];
                item.LastError = err;

                if (item.AttemptCount >= item.MaxAttempts)
                {
                    item.Status = "Failed";
                    item.NextAttemptAtUtc = null;
                }
                else
                {
                    item.Status = "Pending";
                    item.NextAttemptAtUtc = DateTime.UtcNow.AddSeconds(30 * item.AttemptCount);
                }

                _logger.LogWarning(
                    "Email outbox #{Id} ({Category}) to {Recipient} failed attempt {Attempt}/{Max}: {Error}",
                    item.Id,
                    item.Category,
                    item.RecipientEmail,
                    item.AttemptCount,
                    item.MaxAttempts,
                    err);
            }

            await _db.SaveChangesAsync(cancellationToken);
            processed++;

            if (processed < pending.Count && _options.DelayBetweenEmailsMs > 0)
            {
                await Task.Delay(_options.DelayBetweenEmailsMs, cancellationToken);
            }
        }

        return processed;
    }
}
