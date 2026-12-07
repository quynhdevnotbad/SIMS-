// SIMS.Web/Controllers/AuditLogController.cs
// Admin-only MVC Page (DB-level Skip/Take pagination) + REST API endpoint for Observer audit logs.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class AuditLogController : Controller
{
    private readonly IAuditLogService _auditLogService;

    public AuditLogController(IAuditLogService auditLogService)
    {
        _auditLogService = auditLogService;
    }

    [HttpGet("/AuditLog")]
    public async Task<IActionResult> Index(string? eventType, int page = 1, int pageSize = 20)
    {
        var vm = new AuditLogListViewModel
        {
            EventType = eventType,
            AvailableEventTypes = await _auditLogService.GetEventTypesAsync(),
            Paged = await _auditLogService.GetPagedAsync(eventType, page, pageSize)
        };
        return View(vm);
    }

    /// <summary>
    /// REST API endpoint: GET /api/audit-logs (Admin only)
    /// </summary>
    [HttpGet("/api/audit-logs")]
    [ProducesResponseType(typeof(List<AuditLogRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ApiGetAuditLogs([FromQuery] int take = 100)
    {
        var logs = await _auditLogService.GetRecentAsync(take);
        return Ok(logs);
    }
}
