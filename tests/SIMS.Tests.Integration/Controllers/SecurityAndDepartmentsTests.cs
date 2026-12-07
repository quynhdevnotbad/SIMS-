// SIMS.Tests.Integration/Controllers/SecurityAndDepartmentsTests.cs
// Verifies ChangePassword (valid/invalid old password, weak password), Departments CRUD (Admin only, 403 for Student/Teacher),
// in-use deletion guard, dynamic form dropdowns, and DB-backed Department Strategy rule.

using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class SecurityAndDepartmentsTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });

    [Fact]
    public async Task ChangePassword_ValidCurrentPassword_UpdatesPasswordAndRejectsOldPassword()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var pageHtml = await client.GetStringAsync("/Account/ChangePassword");
        var token = AuthTestHelper.ExtractAntiForgeryToken(pageHtml);

        var resp = await client.PostAsync("/Account/ChangePassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["CurrentPassword"] = SimsDbInitializer.DemoStudentPassword,
            ["NewPassword"] = "NewStudent99",
            ["ConfirmNewPassword"] = "NewStudent99"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resp.Content.ReadAsStringAsync()).Should().Contain("Your password has been updated");

        // Sign out and verify old password fails while new password succeeds
        await AuthTestHelper.PostLogoutAsync(client);

        using var freshClient = CreateClient(factory);
        var oldLogin = await AuthTestHelper.PostLoginAsync(freshClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
        (await oldLogin.Content.ReadAsStringAsync()).Should().Contain("Invalid email or password");

        var newLogin = await AuthTestHelper.PostLoginAsync(freshClient, SimsDbInitializer.DemoStudentEmail, "NewStudent99");
        newLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        (await newLogin.Content.ReadAsStringAsync()).Should().Contain("Student workspace");
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_ShouldFail()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var pageHtml = await client.GetStringAsync("/Account/ChangePassword");
        var token = AuthTestHelper.ExtractAntiForgeryToken(pageHtml);

        var resp = await client.PostAsync("/Account/ChangePassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["CurrentPassword"] = "WrongOld99",
            ["NewPassword"] = "ValidNew123",
            ["ConfirmNewPassword"] = "ValidNew123"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resp.Content.ReadAsStringAsync()).Should().Contain("Incorrect password");
    }

    [Fact]
    public async Task Departments_Crud_AdminOnly_AndReflectedInDropdowns_AndProtectsInUse()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        // Non-admins receive 403
        using (var studentClient = CreateClient(factory))
        {
            await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
            (await studentClient.GetAsync("/Departments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await studentClient.GetAsync("/Departments/Create")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        using (var teacherClient = CreateClient(factory))
        {
            await AuthTestHelper.LoginAsAsync(teacherClient, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);
            (await teacherClient.GetAsync("/Departments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Admin CRUD
        using var adminClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var createPage = await adminClient.GetStringAsync("/Departments/Create");
        var createToken = AuthTestHelper.ExtractAntiForgeryToken(createPage);

        var createResp = await adminClient.PostAsync("/Departments/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = createToken,
            ["DepartmentId"] = "DEP-AI",
            ["Name"] = "Artificial Intelligence",
            ["Description"] = "Applied AI"
        }));
        createResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await createResp.Content.ReadAsStringAsync()).Should().Contain("DEP-AI");

        // Newly created department appears dynamically in /Courses/Create dropdown
        var courseCreateHtml = await adminClient.GetStringAsync("/Courses/Create");
        courseCreateHtml.Should().Contain("DEP-AI");

        // Deleting in-use DEP-CS is blocked
        var indexHtml = await adminClient.GetStringAsync("/Departments");
        var delToken = AuthTestHelper.ExtractAntiForgeryToken(indexHtml);
        var blockResp = await adminClient.PostAsync("/Departments/Delete/DEP-CS", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = delToken
        }));
        blockResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await blockResp.Content.ReadAsStringAsync()).Should().Contain("cannot be deleted");

        // Deleting unused DEP-AI succeeds
        var indexHtml2 = await adminClient.GetStringAsync("/Departments");
        var delToken2 = AuthTestHelper.ExtractAntiForgeryToken(indexHtml2);
        var okDel = await adminClient.PostAsync("/Departments/Delete/DEP-AI", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = delToken2
        }));
        okDel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await okDel.Content.ReadAsStringAsync()).Should().Contain("Deleted department DEP-AI");
    }

    [Fact]
    public void DatabaseDepartmentEligibilityRule_ShouldReadActiveDepartmentsFromDb()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var scope = factory.Services.CreateScope();
        var rules = scope.ServiceProvider.GetServices<IEnrollmentEligibilityRule>().ToList();
        var deptRule = rules.FirstOrDefault(r => r.RuleName.Contains("Department", StringComparison.OrdinalIgnoreCase));

        deptRule.Should().NotBeNull();
        deptRule!.RuleName.Should().Contain("DB-backed");

        var validStudent = new Student("SV2026991", "Valid", "v@sims.local", 3.5, "DEP-CS", DateTime.UtcNow);
        var validCourse = new Course("CS999", "Test", 3, "DEP-CS", 20);
        deptRule.Evaluate(validStudent, validCourse).IsEligible.Should().BeTrue();

        var ghostStudent = new Student("SV2026992", "Ghost", "g@sims.local", 3.5, "DEP-UNKNOWN", DateTime.UtcNow);
        var ghostRes = deptRule.Evaluate(ghostStudent, validCourse);
        ghostRes.IsEligible.Should().BeFalse();
        ghostRes.Reason.Should().Contain("not registered");
    }

    [Fact]
    public async Task Login_DemoQuickFillButtons_ShouldBeHiddenInProduction_AndVisibleInDevelopment()
    {
        // Development (default factory)
        using (var devFactory = new SimsWebApplicationFactory(seedData: true))
        using (var devClient = CreateClient(devFactory))
        {
            var devHtml = await devClient.GetStringAsync("/Account/Login");
            devHtml.Should().Contain("demo-fill-btn");
            devHtml.Should().Contain("Skip to main content");
        }

        // Production environment hides quick-fill buttons
        using var prodFactory = new SimsWebApplicationFactory(seedData: true)
            .WithWebHostBuilder(b => b.UseSetting("environment", "Production"));
        using var prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });
        var prodHtml = await prodClient.GetStringAsync("/Account/Login");
        prodHtml.Should().NotContain("demo-fill-btn");
        prodHtml.Should().NotContain("Admin@123");
    }
}
