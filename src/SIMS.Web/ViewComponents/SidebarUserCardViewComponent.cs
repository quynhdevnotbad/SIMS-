// SIMS.Web/ViewComponents/SidebarUserCardViewComponent.cs
// Shared sidebar user card rendered identically across Admin, Teacher, and Student layouts.

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SIMS.Infrastructure.Identity;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.ViewComponents;

public class SidebarUserCardViewComponent : ViewComponent
{
    private readonly IAccountService _accountService;

    public SidebarUserCardViewComponent(IAccountService accountService)
    {
        _accountService = accountService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var principal = HttpContext.User;

        var email = principal.FindFirstValue(ClaimTypes.Email)
            ?? principal.Identity?.Name
            ?? string.Empty;

        var canonicalRole = principal.IsInRole(SimsRoles.Admin)
            ? SimsRoles.Admin
            : principal.IsInRole(SimsRoles.Teacher)
                ? SimsRoles.Teacher
                : SimsRoles.Student;

        var fullNameClaim = principal.FindFirstValue(SimsClaimTypes.FullName);

        // Prefer live user context (keeps linked Student/Teacher record updates in sync); fall back to claims.
        var ctx = await _accountService.GetCurrentUserContextAsync(principal);
        if (ctx != null)
        {
            email = string.IsNullOrWhiteSpace(ctx.Email) ? email : ctx.Email;
            canonicalRole = ctx.Role;
        }

        var candidateName = ctx != null && !UserDisplayHelper.IsRolePlaceholder(ctx.FullName)
            ? ctx.FullName
            : fullNameClaim;

        var displayName = UserDisplayHelper.ResolveDisplayName(candidateName, email);
        var initials = UserDisplayHelper.GetInitials(displayName);

        var vm = new SidebarUserCardViewModel(
            displayName,
            string.IsNullOrWhiteSpace(email) ? "user@sims.local" : email,
            initials,
            canonicalRole);

        return View(vm);
    }
}
