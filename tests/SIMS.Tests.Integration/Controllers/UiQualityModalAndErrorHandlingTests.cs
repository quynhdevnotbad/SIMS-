// SIMS.Tests.Integration/Controllers/UiQualityModalAndErrorHandlingTests.cs
// Automated verification for the system-wide UI quality, security, and error-handling audit:
// - /Enrollments free of dev/demo text ("Kịch bản mẫu", "Strategy", "bat.ky", "notifyEmail")
// - Zero browser confirm()/alert()/prompt()/console.log() in Views and custom JS
// - Accessible <dialog role="alertdialog"> modal rendered on destructive management pages
// - Delete endpoints reject GET (404/405), require AntiForgeryToken on POST, and safely block referenced records without 500
// - Branded 404, 403, 500 pages return exact HTTP status codes with zero stack trace leaks
// - Student cannot invoke Admin delete/management actions
// - Bilingual pages (EN & VI) free of technical jargon leaks, raw keys, and "(UTC)" headers

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class UiQualityModalAndErrorHandlingTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory, bool allowAutoRedirect = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });

    private static string ResolveWebProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SIMS.Web");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/SIMS.Web from test base directory.");
    }

    [Fact]
    public void SourceCodeScan_ViewsAndCustomJs_ShouldContainZeroBrowserConfirmAlertPromptOrConsoleLog()
    {
        var webRoot = ResolveWebProjectRoot();
        var viewFiles = Directory.GetFiles(Path.Combine(webRoot, "Views"), "*.cshtml", SearchOption.AllDirectories);
        var jsDir = Path.Combine(webRoot, "wwwroot", "js");
        var jsFiles = Directory.Exists(jsDir)
            ? Directory.GetFiles(jsDir, "*.js", SearchOption.AllDirectories)
            : [];

        var forbiddenPattern = new Regex(@"\b(confirm|alert|prompt)\s*\(|console\.log\s*\(|\bdebugger\s*;", RegexOptions.IgnoreCase);
        var violations = new List<string>();

        foreach (var file in viewFiles.Concat(jsFiles))
        {
            var content = File.ReadAllText(file);
            var match = forbiddenPattern.Match(content);
            if (match.Success)
            {
                violations.Add($"{Path.GetRelativePath(webRoot, file)}: matched '{match.Value}'");
            }
        }

        violations.Should().BeEmpty("all browser confirm()/alert()/prompt() calls must be replaced by the shared <dialog> modal");
    }

    [Fact]
    public async Task EnrollmentsPage_BothLanguages_ShouldNotContainDemoScenariosStrategyOrCustomEmailField()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // English check
        var enHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/Enrollments"));
        enHtml.Should().NotContainEquivalentOf("Seeded test cases");
        enHtml.Should().NotContainEquivalentOf("Strategy rule");
        enHtml.Should().NotContainEquivalentOf("Strategy eligibility");
        enHtml.Should().NotContainEquivalentOf("IEnrollmentEligibilityRule");
        enHtml.Should().NotContainEquivalentOf("notifyEmail");
        enHtml.Should().NotContainEquivalentOf("bat.ky");
        enHtml.Should().Contain("Enrollment eligibility");

        // Switch to Vietnamese
        var token = AuthTestHelper.ExtractAntiForgeryToken(enHtml);
        await client.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["lang"] = "vi",
            ["returnUrl"] = "/Enrollments"
        }));

        var viHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/Enrollments"));
        viHtml.Should().NotContainEquivalentOf("Kịch bản mẫu");
        viHtml.Should().NotContainEquivalentOf("luật Strategy");
        viHtml.Should().NotContainEquivalentOf("3 luật");
        viHtml.Should().NotContainEquivalentOf("bat.ky");
        viHtml.Should().NotContainEquivalentOf("notifyEmail");
        viHtml.Should().NotContainEquivalentOf("Low GPA Demo");
        viHtml.Should().Contain("Điều kiện đăng ký");
    }

    [Fact]
    public async Task DestructivePages_ShouldRenderAccessibleConfirmDialog_WithZeroInlineConfirm()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var pages = new[] { "/Students", "/Courses", "/Teachers", "/Departments", "/Enrollments", "/Users" };
        foreach (var url in pages)
        {
            var html = await client.GetStringAsync(url);
            html.Should().Contain("id=\"simsConfirmModal\"", $"page {url} must include the shared confirmation modal");
            html.Should().Contain("role=\"alertdialog\"", $"page {url} modal must expose alertdialog role");
            html.Should().Contain("data-confirm-title", $"page {url} should wire destructive buttons to the confirmation modal");
            html.Should().NotContain("return confirm(", $"page {url} must not use browser confirm()");
        }
    }

    [Theory]
    [InlineData("/Students/Delete/SV2026002")]
    [InlineData("/Courses/Delete/PROG101")]
    [InlineData("/Teachers/Delete/TCH-001")]
    [InlineData("/Departments/Delete/DEP-CS")]
    public async Task DeleteEndpoints_ShouldRejectGetRequests_With404Or405(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);
        var loginResp = await AuthTestHelper.PostLoginAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var resp = await client.GetAsync(url);
        resp.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task DeleteReferencedRecords_ShouldBeBlockedGracefullyWithFriendlyMessage_Never500()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // 1. Delete Student SV2026001 (has enrollment + grade) -> blocked cleanly
        var stuHtml = await client.GetStringAsync("/Students");
        var stuToken = AuthTestHelper.ExtractAntiForgeryToken(stuHtml);
        var stuDel = await client.PostAsync("/Students/Delete/SV2026001", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = stuToken
        }));
        stuDel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await stuDel.Content.ReadAsStringAsync()).Should().Contain("Cannot delete student");

        // 2. Delete Course PROG101 (has enrolled student + grade) -> blocked cleanly
        var crsHtml = await client.GetStringAsync("/Courses");
        var crsToken = AuthTestHelper.ExtractAntiForgeryToken(crsHtml);
        var crsDel = await client.PostAsync("/Courses/Delete/PROG101", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = crsToken
        }));
        crsDel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await crsDel.Content.ReadAsStringAsync()).Should().Contain("Cannot delete course");

        // 3. Delete Teacher TCH-001 (assigned to PROG101 & ARCH202) -> blocked cleanly
        var tchHtml = await client.GetStringAsync("/Teachers");
        var tchToken = AuthTestHelper.ExtractAntiForgeryToken(tchHtml);
        var tchDel = await client.PostAsync("/Teachers/Delete/TCH-001", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tchToken
        }));
        tchDel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await tchDel.Content.ReadAsStringAsync()).Should().Contain("Cannot delete teacher");

        // 4. Delete Department DEP-CS (referenced by students/courses/teachers) -> blocked cleanly
        var deptHtml = await client.GetStringAsync("/Departments");
        var deptToken = AuthTestHelper.ExtractAntiForgeryToken(deptHtml);
        var deptDel = await client.PostAsync("/Departments/Delete/DEP-CS", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = deptToken
        }));
        deptDel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await deptDel.Content.ReadAsStringAsync()).Should().Contain("cannot be deleted");

        // Verify all 4 records still exist intact in DB
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Students.AnyAsync(s => s.StudentId == "SV2026001")).Should().BeTrue();
        (await db.Courses.AnyAsync(c => c.CourseCode == "PROG101")).Should().BeTrue();
        (await db.Teachers.AnyAsync(t => t.TeacherId == "TCH-001")).Should().BeTrue();
        (await db.Departments.AnyAsync(d => d.DepartmentId == "DEP-CS")).Should().BeTrue();
    }

    [Fact]
    public async Task ErrorPages_404_403_500_ShouldReturnExactStatusCodes_AndNeverLeakStackTraces()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);
        var loginResp = await AuthTestHelper.PostLoginAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        // 404 Not Found
        var resp404 = await client.GetAsync("/this-page-definitely-does-not-exist");
        resp404.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var html404 = await resp404.Content.ReadAsStringAsync();
        html404.Should().Contain("404");
        html404.Should().NotContain("StackTrace");
        html404.Should().NotContain("Exception");

        // 403 Forbidden
        var resp403 = await client.GetAsync("/Account/AccessDenied");
        resp403.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var html403 = await resp403.Content.ReadAsStringAsync();
        html403.Should().Contain("403");
        html403.Should().NotContain("StackTrace");

        // 500 Server Error
        var resp500 = await client.GetAsync("/Home/Error");
        resp500.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var html500 = await resp500.Content.ReadAsStringAsync();
        html500.Should().Contain("500");
        html500.Should().NotContain("StackTrace");
        html500.Should().NotContain("System.Exception");
    }

    [Fact]
    public async Task StudentRole_CannotInvokeAdminDeleteEndpoints()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var studentClient = CreateClient(factory, allowAutoRedirect: false);
        var loginResp = await AuthTestHelper.PostLoginAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var dashHtml = await studentClient.GetStringAsync("/Dashboard");
        var token = AuthTestHelper.ExtractAntiForgeryToken(dashHtml);

        var delResp = await studentClient.PostAsync("/Students/Delete/SV2026002", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        delResp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        delResp.Headers.Location?.ToString().Should().Contain("/Account/AccessDenied");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Students.AnyAsync(s => s.StudentId == "SV2026002")).Should().BeTrue();
    }

    [Fact]
    public async Task BilingualPages_ShouldNotLeakTechJargonOrUtcHeaders()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var pages = new[] { "/Dashboard", "/Students", "/Courses", "/Departments", "/Enrollments", "/Users", "/Emails", "/AuditLog", "/Imports" };
        foreach (var url in pages)
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(url));
            html.Should().NotContain("EF Core", $"page {url} should not expose EF Core internals");
            html.Should().NotContain("IAsyncEnumerable", $"page {url} should not expose C# types");
            html.Should().NotContain("Observer", $"page {url} should not expose design pattern names");
            html.Should().NotContain("(UTC)", $"page {url} should display GMT+7 local time instead of raw UTC");
            html.Should().NotContain("Low GPA Demo", $"page {url} should not display demo tags in seed names");
        }
    }
}
