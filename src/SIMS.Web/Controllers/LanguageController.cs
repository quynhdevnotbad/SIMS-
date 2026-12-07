// SIMS.Web/Controllers/LanguageController.cs
// Public language switch endpoint setting the SIMS.Lang cookie and returning safely to the current page.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[AllowAnonymous]
public class LanguageController : Controller
{
    // UI display language preference cookie (en/vi) does not mutate server or account state.
    // Ignoring antiforgery prevents stale-token 400 errors after session timeout or server restart.
    [HttpPost("/Language/Set")]
    [IgnoreAntiforgeryToken]
    public IActionResult Set(string lang, string? returnUrl = null)
    {
        var normalized = UiLocalizer.Normalize(lang);

        Response.Cookies.Append(
            UiLocalizer.CookieName,
            normalized,
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = false,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            });

        if (!string.IsNullOrWhiteSpace(returnUrl) &&
            Url.IsLocalUrl(returnUrl) &&
            !returnUrl.StartsWith("/Home/StatusCode", StringComparison.OrdinalIgnoreCase) &&
            !returnUrl.StartsWith("/Home/Error", StringComparison.OrdinalIgnoreCase))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }
}
