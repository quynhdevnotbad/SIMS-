// SIMS.Web/Controllers/UsersController.cs
// Admin-only User account management: list users, lock/unlock accounts, change roles.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class UsersController : Controller
{
    private readonly IAccountService _accountService;
    private readonly IAdminProvisioningService _provisioningService;
    private readonly IEmailOutboxService _emailOutbox;

    public UsersController(
        IAccountService accountService,
        IAdminProvisioningService provisioningService,
        IEmailOutboxService emailOutbox)
    {
        _accountService = accountService;
        _provisioningService = provisioningService;
        _emailOutbox = emailOutbox;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        var vm = new UserManagementViewModel
        {
            CurrentAdminUserId = ctx?.UserId ?? string.Empty,
            Users = await _accountService.GetAllUsersAsync()
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLock(string userId)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        var res = await _accountService.ToggleLockoutAsync(userId, ctx?.UserId ?? string.Empty, ctx?.Email ?? "admin");
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string userId, string newRole)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        var res = await _accountService.ChangeUserRoleAsync(userId, newRole, ctx?.UserId ?? string.Empty, ctx?.Email ?? "admin");
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string userId, string deliveryMode = "TempPassword", CancellationToken cancellationToken = default)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var res = await _provisioningService.ResetUserPasswordAsync(
            userId,
            adminEmail,
            passwordMode: "Auto",
            manualPassword: null,
            emailDeliveryMode: deliveryMode,
            cancellationToken: cancellationToken);

        if (!res.Success)
        {
            TempData["ErrorMessage"] = string.Join("; ", res.Errors);
            return RedirectToAction(nameof(Index));
        }

        if (!string.IsNullOrWhiteSpace(res.GeneratedPassword))
        {
            var loginUrl = Url.Action("Login", "Account", null, Request.Scheme) ?? "/Account/Login";
            var emailMsg = EmailTemplates.PasswordResetWithTempPassword(res.FullName!, res.Email!, res.GeneratedPassword, loginUrl);
            await _emailOutbox.EnqueueAsync(res.Email!, res.FullName, emailMsg, adminEmail, cancellationToken);

            TempData["OneTimeCredentialNotice"] =
                $"Password reset for {res.FullName} ({res.Email}). New temporary password (shown once): {res.GeneratedPassword}";
        }
        else if (!string.IsNullOrWhiteSpace(res.ResetToken))
        {
            var resetUrl = Url.Action("ResetPassword", "Account", new { email = res.Email, token = res.ResetToken }, Request.Scheme)
                ?? $"/Account/ResetPassword?email={Uri.EscapeDataString(res.Email!)}&token={Uri.EscapeDataString(res.ResetToken)}";
            var emailMsg = EmailTemplates.PasswordResetLink(res.FullName!, res.Email!, resetUrl);
            await _emailOutbox.EnqueueAsync(res.Email!, res.FullName, emailMsg, adminEmail, cancellationToken);

            TempData["SuccessMessage"] = $"Queued one-time password setup link email for {res.Email}.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendAccountInfo(string userId, CancellationToken cancellationToken = default)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var res = await _provisioningService.PrepareResendAccountEmailAsync(userId, adminEmail, cancellationToken);
        if (!res.Success)
        {
            TempData["ErrorMessage"] = string.Join("; ", res.Errors);
            return RedirectToAction(nameof(Index));
        }

        if (!string.IsNullOrWhiteSpace(res.ResetToken))
        {
            var resetUrl = Url.Action("ResetPassword", "Account", new { email = res.Email, token = res.ResetToken }, Request.Scheme)
                ?? $"/Account/ResetPassword?email={Uri.EscapeDataString(res.Email!)}&token={Uri.EscapeDataString(res.ResetToken)}";
            var roleLabelVi = res.Role == SimsRoles.Teacher ? "Giảng viên" : (res.Role == SimsRoles.Admin ? "Quản trị" : "Sinh viên");
            var emailMsg = EmailTemplates.AccountCreatedWithSetupLink(
                res.FullName!,
                res.Email!,
                roleLabelVi,
                res.RecordId ?? "SIMS",
                "Nhà trường",
                resetUrl);
            await _emailOutbox.EnqueueAsync(res.Email!, res.FullName, emailMsg, adminEmail, cancellationToken);
        }

        TempData["SuccessMessage"] = $"Queued account setup email for {res.Email}.";
        return RedirectToAction(nameof(Index));
    }
}
