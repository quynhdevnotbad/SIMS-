// SIMS.Web/Program.cs
// ASP.NET Core MVC + ASP.NET Core Identity + Role-Based Authorization + REST API + OpenAPI/Swagger for SIMS (Unit 20).

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.WebEncoders;
using SIMS.Application;
using SIMS.Infrastructure;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Resolve default data directory at project/data
var projectRoot = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", ".."));
var defaultDataDir = Path.Combine(projectRoot, "data");
if (!Directory.Exists(defaultDataDir))
{
    defaultDataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
}

// 1. Clean Architecture DI Registration
builder.Services.AddSimsDatabaseInfrastructure(builder.Configuration, defaultDataDir);
builder.Services.AddSimsApplication();
builder.Services.AddSimsBatchedCsvImport();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IUiLocalizer, UiLocalizer>();

// 2. ASP.NET Core Identity + Cookie Authentication
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<SimsDbContext>()
.AddClaimsPrincipalFactory<SimsUserClaimsPrincipalFactory>()
.AddDefaultTokenProviders();

// Password reset & account setup tokens expire after 1 hour (single-use via SecurityStamp)
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    options.TokenLifespan = TimeSpan.FromHours(1);
});

// Optional Google OAuth 2.0 external authentication (authenticate-only; ClientId/Secret from user-secrets or env)
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    builder.Services.AddAuthentication().AddGoogle("Google", options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
        options.CallbackPath = "/signin-google";
        options.Scope.Add("email");
        options.Scope.Add("profile");
        options.ClaimActions.MapJsonKey("email_verified", "email_verified");
        options.SaveTokens = false;
    });
}

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "SIMS.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);

    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api") ||
            (context.Request.Path.StartsWithSegments("/swagger") &&
             context.Request.Path.Value?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api") ||
            (context.Request.Path.StartsWithSegments("/swagger") &&
             context.Request.Path.Value?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

// 3. Default Fallback Authorization Policy: entire site requires authentication unless [AllowAnonymous]
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// 4. MVC Views + REST API Controllers + Swagger/OpenAPI
builder.Services.Configure<WebEncoderOptions>(options =>
{
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All);
});
builder.Services.AddControllersWithViews();
builder.Services.AddHostedService<EmailOutboxBackgroundService>();

// Rate limiting for sensitive authentication endpoints (Login & ForgotPassword)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-strict", httpContext =>
    {
        var cfg = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = cfg.GetValue<int>("RateLimiting:AuthPermitLimit", 20);
        var windowSeconds = cfg.GetValue<int>("RateLimiting:AuthWindowSeconds", 60);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "local",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
                QueueLimit = 0
            });
    });
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "SIMS Unit 20 REST API",
        Version = "v1",
        Description = "Student Information Management System (SIMS) - Clean Architecture, SOLID, GoF Patterns, ASP.NET Core Identity & EF Core"
    });
});

// Allow larger CSV uploads (up to 100 MB) for big dataset testing
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = 100 * 1024 * 1024;
});

var app = builder.Build();

// 5. Initialize Database & Seed Roles + Demo Accounts + Sample Data
var shouldSeed = builder.Configuration.GetValue<bool>("Database:SeedData", true);
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await SimsDbInitializer.InitializeAsync(scope.ServiceProvider, logger, seedData: shouldSeed);
}

// 6. HTTP Pipeline
var enUs = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(enUs),
    SupportedCultures = [enUs],
    SupportedUICultures = [enUs]
});

app.UseExceptionHandler("/Home/Error");
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) &&
           !ctx.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase),
    branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}"));

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Enforce first-login password change for password-authenticated accounts with MustChangePassword = true
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        context.User.HasClaim(SimsClaimTypes.MustChangePassword, "true") &&
        !context.User.HasClaim(SimsClaimTypes.AuthMethod, "google"))
    {
        var path = context.Request.Path;
        var isAllowed =
            path.StartsWithSegments("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/Language/Set", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/css", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/js", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/lib", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase);

        if (!isAllowed)
        {
            if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = "Password change required before accessing this resource." });
                return;
            }

            context.Response.Redirect("/Account/ChangePassword");
            return;
        }
    }

    await next();
});

// Require Admin authentication for Swagger UI & OpenAPI JSON
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/swagger"))
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            if (context.Request.Path.Value?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            var returnUrl = Uri.EscapeDataString(context.Request.Path + context.Request.QueryString);
            context.Response.Redirect($"/Account/Login?ReturnUrl={returnUrl}");
            return;
        }

        if (!context.User.IsInRole(SimsRoles.Admin))
        {
            if (context.Request.Path.Value?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            context.Response.Redirect("/Account/AccessDenied");
            return;
        }
    }

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SIMS Unit 20 API v1");
        c.RoutePrefix = "swagger";
    });
}

app.Map("/Account/Register", () => Results.NotFound()).AllowAnonymous();
app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

// Expose Program class for WebApplicationFactory<Program> in SIMS.Tests.Integration
public partial class Program { }
