// SIMS.Infrastructure/Email/IEmailOutboxService.cs
// Outbox queue abstraction for asynchronous email delivery, retry, and Admin history inspection.

using SIMS.Infrastructure.Services;

namespace SIMS.Infrastructure.Email;

public record EmailOutboxEnqueueItem(
    string RecipientEmail,
    string? RecipientName,
    RenderedEmail Email,
    string? CreatedByEmail = null);

public record EmailOutboxDto(
    int Id,
    string RecipientEmail,
    string? RecipientName,
    string Subject,
    string Category,
    string Status,
    int AttemptCount,
    int MaxAttempts,
    string? LastError,
    DateTime CreatedAtUtc,
    DateTime? SentAtUtc,
    string? CreatedByEmail);

public record EmailOutboxCountsDto(int Total, int Pending, int Sent, int Failed);

public interface IEmailOutboxService
{
    Task<int> EnqueueAsync(
        string recipientEmail,
        string? recipientName,
        RenderedEmail email,
        string? createdByEmail = null,
        CancellationToken cancellationToken = default);

    Task<int> EnqueueBatchAsync(
        IEnumerable<EmailOutboxEnqueueItem> items,
        CancellationToken cancellationToken = default);

    Task<PagedResult<EmailOutboxDto>> GetPagedAsync(
        string? status = null,
        string? category = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<EmailOutboxCountsDto> GetCountsAsync(CancellationToken cancellationToken = default);

    Task<(bool Success, string Message)> RetryAsync(
        int id,
        string adminEmail,
        CancellationToken cancellationToken = default);

    Task<(bool Success, string Message)> SendSingleNowAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<int> ClearPendingDemoEmailsAsync(
        string adminEmail,
        CancellationToken cancellationToken = default);

    Task<int> ProcessPendingBatchAsync(CancellationToken cancellationToken = default);
}
