// SIMS.Web/Controllers/DepartmentsController.cs
// Admin-only CRUD controller for Academic Departments (backed by IDepartmentService).

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class DepartmentsController : Controller
{
    private readonly IDepartmentService _departmentService;

    public DepartmentsController(IDepartmentService departmentService)
    {
        _departmentService = departmentService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var items = await _departmentService.GetAllSummariesAsync();
        return View(items);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new DepartmentFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DepartmentFormViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var res = await _departmentService.CreateAsync(model.DepartmentId, model.Name, model.Description);
        if (!res.Success)
        {
            ModelState.AddModelError(string.Empty, res.Message);
            return View(model);
        }

        TempData["SuccessMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var dept = await _departmentService.GetByIdAsync(id);
        if (dept == null)
        {
            TempData["ErrorMessage"] = $"Department '{id}' was not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(new DepartmentFormViewModel
        {
            DepartmentId = dept.DepartmentId,
            Name = dept.Name,
            Description = dept.Description
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(DepartmentFormViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var res = await _departmentService.UpdateAsync(model.DepartmentId, model.Name, model.Description);
        if (!res.Success)
        {
            ModelState.AddModelError(string.Empty, res.Message);
            return View(model);
        }

        TempData["SuccessMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var res = await _departmentService.DeleteAsync(id);
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }
}
