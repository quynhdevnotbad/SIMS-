// SIMS.Web/Controllers/HomeController.cs
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace SIMS.Web.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
public class HomeController : Controller
{
    [Authorize]
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Dashboard");
    }

    [AllowAnonymous]
    [Route("/Home/Error")]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        var feature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        if (feature?.Path?.StartsWith("/api", StringComparison.OrdinalIgnoreCase) == true)
        {
            return new JsonResult(new { error = "An unexpected server error occurred." })
            {
                StatusCode = StatusCodes.Status500InternalServerError
            };
        }

        return View();
    }

    [AllowAnonymous]
    [Route("/Home/StatusCode/{code:int}")]
    public IActionResult StatusCodePage(int code)
    {
        var normalized = code is >= 400 and <= 599 ? code : StatusCodes.Status404NotFound;
        Response.StatusCode = normalized;
        return View("StatusCode", normalized);
    }
}
