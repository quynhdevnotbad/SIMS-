// SIMS.Web/Controllers/RegistrationPeriodsController.cs
// Admin CRUD + toggle management for course registration periods (with GMT+7 inclusive validation and AuditLog tracking).

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class RegistrationPeriodsController : Controller
{
    private readonly IRegistrationPeriodService _periodService;
    private readonly IDepartmentService _departmentService;
    private readonly IClock _clock;

    public RegistrationPeriodsController(
        IRegistrationPeriodService periodService,
        IDepartmentService departmentService,
        IClock clock)
    {
        _periodService = periodService;
        _departmentService = departmentService;
        _clock = clock;
    }

    [HttpGet("/RegistrationPeriods")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var periods = await _periodService.GetAllAsync(cancellationToken);
        var departments = await _departmentService.GetAllAsync();

        var vm = new RegistrationPeriodIndexViewModel
        {
            TodayVietnam = _clock.VietnamToday,
            Periods = periods,
            DepartmentNames = departments.ToDictionary(d => d.DepartmentId, d => d.Name, StringComparer.OrdinalIgnoreCase)
        };
        return View(vm);
    }

    [HttpGet("/RegistrationPeriods/Create")]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var today = _clock.VietnamToday;
        var vm = new RegistrationPeriodFormViewModel
        {
            StartDate = today,
            EndDate = today.AddDays(14),
            IsEnabled = true
        };
        await PopulateDepartmentsAsync(vm, cancellationToken);
        return View(vm);
    }

    [HttpPost("/RegistrationPeriods/Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RegistrationPeriodFormViewModel model, CancellationToken cancellationToken)
    {
        if (model.EndDate < model.StartDate)
        {
            ModelState.AddModelError(nameof(model.EndDate), "Ngày kết thúc không được trước ngày bắt đầu.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateDepartmentsAsync(model, cancellationToken);
            return View(model);
        }

        var adminEmail = User.Identity?.Name ?? "admin";
        var (success, message, _) = await _periodService.CreateAsync(
            model.Name,
            model.StartDate,
            model.EndDate,
            model.IsEnabled,
            model.DepartmentId,
            adminEmail,
            cancellationToken);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, message);
            await PopulateDepartmentsAsync(model, cancellationToken);
            return View(model);
        }

        TempData["SuccessMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("/RegistrationPeriods/Edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var period = await _periodService.GetByIdAsync(id, cancellationToken);
        if (period == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy đợt đăng ký.";
            return RedirectToAction(nameof(Index));
        }

        var vm = new RegistrationPeriodFormViewModel
        {
            Id = period.Id,
            Name = period.Name,
            StartDate = period.StartDate,
            EndDate = period.EndDate,
            IsEnabled = period.IsEnabled,
            DepartmentId = period.DepartmentId
        };
        await PopulateDepartmentsAsync(vm, cancellationToken);
        return View(vm);
    }

    [HttpPost("/RegistrationPeriods/Edit/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, RegistrationPeriodFormViewModel model, CancellationToken cancellationToken)
    {
        model.Id = id;
        if (model.EndDate < model.StartDate)
        {
            ModelState.AddModelError(nameof(model.EndDate), "Ngày kết thúc không được trước ngày bắt đầu.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateDepartmentsAsync(model, cancellationToken);
            return View(model);
        }

        var adminEmail = User.Identity?.Name ?? "admin";
        var (success, message) = await _periodService.UpdateAsync(
            id,
            model.Name,
            model.StartDate,
            model.EndDate,
            model.IsEnabled,
            model.DepartmentId,
            adminEmail,
            cancellationToken);

        if (!success)
        {
            ModelState.AddModelError(string.Empty, message);
            await PopulateDepartmentsAsync(model, cancellationToken);
            return View(model);
        }

        TempData["SuccessMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/RegistrationPeriods/Toggle/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, CancellationToken cancellationToken)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var (success, message) = await _periodService.ToggleEnabledAsync(id, adminEmail, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/RegistrationPeriods/Delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var adminEmail = User.Identity?.Name ?? "admin";
        var (success, message) = await _periodService.DeleteAsync(id, adminEmail, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateDepartmentsAsync(RegistrationPeriodFormViewModel vm, CancellationToken cancellationToken)
    {
        var depts = await _departmentService.GetAllAsync();
        vm.Departments = depts
            .OrderBy(d => d.DepartmentId, StringComparer.OrdinalIgnoreCase)
            .Select(d => (d.DepartmentId, d.Name))
            .ToList();
    }
}
