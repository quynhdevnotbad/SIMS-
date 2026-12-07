// SIMS.Web/Controllers/EmailsController.cs
// Admin-only Email Outbox monitor: inspect Pending/Sent/Failed email logs, retry failed deliveries, or flush queue now.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class EmailsController : Controller
{
    private readonly IEmailOutboxService _outbox;
    private readonly EmailOptions _emailOptions;

    public EmailsController(
        IEmailOutboxService outbox,
        IOptions<EmailOptions> emailOptions)
    {
        _outbox = outbox;
        _emailOptions = emailOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? status,
        string? category,
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var paged = await _outbox.GetPagedAsync(status, category, search, page, pageSize, cancellationToken);
        var counts = await _outbox.GetCountsAsync(cancellationToken);

        return View(new EmailOutboxListViewModel
        {
            Status = status,
            Category = category,
            Search = search,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount,
            TotalPages = paged.TotalPages,
            StartItem = paged.StartItem,
            EndItem = paged.EndItem,
            Counts = counts,
            IsSmtpConfigured = _emailOptions.IsSmtpConfigured,
            SmtpHostLabel = _emailOptions.IsSmtpConfigured
                ? $"{_emailOptions.Host}:{_emailOptions.Port} ({_emailOptions.Username})"
                : "Development fallback (data/dev-emails/)",
            Items = paged.Items
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(int id, CancellationToken cancellationToken = default)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var res = await _outbox.RetryAsync(id, adminEmail, cancellationToken);
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendNow(int id, CancellationToken cancellationToken = default)
    {
        var res = await _outbox.SendSingleNowAsync(id, cancellationToken);
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearPendingDemo(CancellationToken cancellationToken = default)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var deleted = await _outbox.ClearPendingDemoEmailsAsync(adminEmail, cancellationToken);
        TempData["SuccessMessage"] = deleted > 0
            ? $"Cleared {deleted} pending demo/local email(s) from the outbox."
            : "No pending demo/local emails found to clear.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessNow(CancellationToken cancellationToken = default)
    {
        var processed = await _outbox.ProcessPendingBatchAsync(cancellationToken);
        TempData["SuccessMessage"] = processed > 0
            ? $"Processed {processed} pending email(s) from the outbox."
            : "No pending emails ready to send right now.";

        return RedirectToAction(nameof(Index));
    }
}
