// SIMS.Web/Controllers/TeachersController.cs
// Admin-only Teacher management controller (delegates to ITeacherService, zero DbContext).

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class TeachersController : Controller
{
    private readonly ITeacherService _teacherService;
    private readonly IAdminProvisioningService _provisioningService;
    private readonly IEmailOutboxService _emailOutbox;

    public TeachersController(
        ITeacherService teacherService,
        IAdminProvisioningService provisioningService,
        IEmailOutboxService emailOutbox)
    {
        _teacherService = teacherService;
        _provisioningService = provisioningService;
        _emailOutbox = emailOutbox;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var teachers = await _teacherService.GetAllAsync();
        return View(teachers);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new TeacherFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TeacherFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        var adminEmail = User.Identity?.Name ?? "admin";
        var res = await _provisioningService.CreateTeacherWithAccountAsync(new AdminCreateTeacherRequest(
            TeacherId: model.TeacherId,
            FullName: model.FullName,
            Email: model.Email,
            DepartmentId: model.DepartmentId,
            PasswordMode: model.PasswordMode,
            ManualPassword: model.ManualPassword,
            EmailDeliveryMode: model.EmailDeliveryMode,
            AdminEmail: adminEmail), cancellationToken);

        if (!res.Success)
        {
            foreach (var err in res.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        var loginUrl = Url.Action("Login", "Account", null, Request.Scheme) ?? "/Account/Login";
        RenderedEmail renderedEmail;
        if (string.Equals(res.EmailDeliveryMode, "SetPasswordLink", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(res.ResetToken))
        {
            var setupLink = Url.Action("ResetPassword", "Account", new { email = res.Email, token = res.ResetToken }, Request.Scheme)
                ?? $"/Account/ResetPassword?email={Uri.EscapeDataString(res.Email!)}&token={Uri.EscapeDataString(res.ResetToken)}";
            renderedEmail = EmailTemplates.AccountCreatedWithSetupLink(
                res.FullName!,
                res.Email!,
                "Giảng viên",
                res.RecordId!,
                model.DepartmentId,
                setupLink);
        }
        else
        {
            renderedEmail = EmailTemplates.AccountCreatedWithTempPassword(
                res.FullName!,
                res.Email!,
                "Giảng viên",
                res.RecordId!,
                model.DepartmentId,
                res.GeneratedPassword ?? string.Empty,
                loginUrl);
        }

        await _emailOutbox.EnqueueAsync(res.Email!, res.FullName, renderedEmail, adminEmail, cancellationToken);

        if (string.Equals(model.PasswordMode, "Auto", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(res.GeneratedPassword))
        {
            TempData["OneTimeCredentialNotice"] =
                $"Account created for {res.FullName} ({res.RecordId} / {res.Email}). Temporary password (shown once): {res.GeneratedPassword}";
        }
        else
        {
            TempData["SuccessMessage"] = $"Created teacher {res.RecordId} ({res.FullName}) and queued account email for {res.Email}.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var teacher = await _teacherService.GetByTeacherIdAsync(id);
        if (teacher == null)
        {
            TempData["ErrorMessage"] = $"Teacher '{id}' was not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(new TeacherFormViewModel
        {
            TeacherId = teacher.TeacherId,
            FullName = teacher.FullName,
            Email = teacher.Email,
            DepartmentId = teacher.DepartmentId
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(TeacherFormViewModel model)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(model.TeacherId))
            return View(model);

        var res = await _teacherService.UpdateAsync(model.TeacherId, model.FullName, model.Email, model.DepartmentId);
        if (!res.Success)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Failed to update teacher.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Updated teacher {model.TeacherId}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var res = await _teacherService.DeleteAsync(id);
        if (!res.Success)
            TempData["ErrorMessage"] = res.Error ?? "Failed to delete teacher.";
        else
            TempData["SuccessMessage"] = $"Deleted teacher {id}.";

        return RedirectToAction(nameof(Index));
    }
}
