// SIMS.Web/Controllers/AccountController.cs
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Infrastructure.Email;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

public class AccountController : Controller
{
    private readonly IAccountService _accountService;
    private readonly IAuthenticationSchemeProvider _schemeProvider;
    private readonly IEmailOutboxService _emailOutbox;

    public AccountController(
        IAccountService accountService,
        IAuthenticationSchemeProvider schemeProvider,
        IEmailOutboxService emailOutbox)
    {
        _accountService = accountService;
        _schemeProvider = schemeProvider;
        _emailOutbox = emailOutbox;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Dashboard");
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-strict")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _accountService.LoginAsync(model.Email, model.Password, model.RememberMe);
        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExternalLogin(string provider = "Google", string? returnUrl = null)
    {
        if (!string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] = "Unsupported external login provider.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        var scheme = await _schemeProvider.GetSchemeAsync("Google");
        if (scheme == null)
        {
            TempData["ErrorMessage"] =
                "Đăng nhập bằng Google chưa được cấu hình (thiếu Authentication:Google:ClientId / ClientSecret). Vui lòng xem README.md.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
        var properties = _accountService.ConfigureExternalAuthenticationProperties("Google", redirectUrl ?? "/Account/ExternalLoginCallback");
        return Challenge(properties, "Google");
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null)
    {
        if (!string.IsNullOrWhiteSpace(remoteError))
        {
            ModelState.AddModelError(string.Empty, $"Lỗi xác thực từ Google: {remoteError}");
            return View("Login", new LoginViewModel { ReturnUrl = returnUrl });
        }

        var result = await _accountService.CompleteGoogleLoginAsync();
        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View("Login", new LoginViewModel { ReturnUrl = returnUrl });
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-strict")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        var (eligible, fullName, token) = await _accountService.GeneratePasswordResetTokenIfEligibleAsync(model.Email);
        if (eligible && !string.IsNullOrWhiteSpace(token))
        {
            var resetUrl = Url.Action(nameof(ResetPassword), "Account", new { email = model.Email.Trim(), token }, Request.Scheme)
                ?? $"/Account/ResetPassword?email={Uri.EscapeDataString(model.Email.Trim())}&token={Uri.EscapeDataString(token)}";
            var emailMsg = EmailTemplates.PasswordResetLink(fullName ?? model.Email.Trim(), model.Email.Trim(), resetUrl);
            await _emailOutbox.EnqueueAsync(model.Email.Trim(), fullName, emailMsg, "self-service", cancellationToken);
        }

        // Anti-enumeration: ALWAYS return the exact same neutral view whether email exists or not
        return View(new ForgotPasswordViewModel { Submitted = true });
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword(string? email, string? token)
    {
        return View(new ResetPasswordViewModel
        {
            Email = email ?? string.Empty,
            Token = token ?? string.Empty
        });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var res = await _accountService.ResetPasswordWithTokenAsync(model.Email, model.Token, model.NewPassword);
        if (!res.Success)
        {
            foreach (var err in res.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        TempData["SuccessMessage"] = "Mật khẩu của bạn đã được cập nhật. Bạn có thể đăng nhập ngay bây giờ.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        if (ctx == null)
            return RedirectToAction(nameof(Login));

        return View(new ProfileViewModel
        {
            FullName = ctx.FullName,
            Email = ctx.Email,
            Role = ctx.Role,
            LinkedStudentId = ctx.LinkedStudentId,
            LinkedTeacherId = ctx.LinkedTeacherId
        });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        if (ctx == null)
            return RedirectToAction(nameof(Login));

        model.Email = ctx.Email;
        model.Role = ctx.Role;
        model.LinkedStudentId = ctx.LinkedStudentId;
        model.LinkedTeacherId = ctx.LinkedTeacherId;

        if (!ModelState.IsValid)
            return View(model);

        var result = await _accountService.UpdateProfileAsync(User, model.FullName);
        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        TempData["SuccessMessage"] = "Your profile has been updated.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword()
    {
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _accountService.ChangePasswordAsync(User, model.CurrentPassword, model.NewPassword);
        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        TempData["SuccessMessage"] = "Your password has been updated.";
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _accountService.LogoutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied(string? returnUrl = null)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }
}
