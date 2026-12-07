// SIMS.Tests.Integration/Controllers/SidebarUserCardAndProfileTests.cs
// Verifies shared sidebar user card rendering across Admin/Teacher/Student, "full_name" claims,
// linked Student name resolution, idempotent seed backfill, email-prefix fallback, and live profile edits.

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class SidebarUserCardAndProfileTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });

    private static string ExtractSidebarCardHtml(string fullHtml)
    {
        var start = fullHtml.IndexOf("data-sidebar-user-card", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "the shared sidebar user card must be rendered in _Layout");
        var asideEnd = fullHtml.IndexOf("</aside>", start, StringComparison.Ordinal);
        asideEnd.Should().BeGreaterThan(start);
        return WebUtility.HtmlDecode(fullHtml[start..asideEnd]);
    }

    private static string ExtractElementText(string html, string dataAttribute)
    {
        var match = Regex.Match(
            html,
            $@"data-{Regex.Escape(dataAttribute)}[^>]*>(?<val>[^<]+)<",
            RegexOptions.Singleline);
        match.Success.Should().BeTrue($"expected element with data-{dataAttribute} in sidebar card");
        return match.Groups["val"].Value.Trim();
    }

    [Theory]
    [InlineData(SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword, "System Administrator", "SA", "Admin")]
    [InlineData(SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword, "Trần Quang Minh", "TM", "Teacher")]
    [InlineData(SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword, "Nguyễn Minh Khôi", "NK", "Student")]
    public async Task SidebarUserCard_AfterLogin_DisplaysRealNameInitialsEmailAndSingleRoleBadge(
        string email,
        string password,
        string expectedFullName,
        string expectedInitials,
        string expectedRole)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);

        await AuthTestHelper.LoginAsAsync(client, email, password);
        var html = await client.GetStringAsync("/Dashboard");
        var cardHtml = ExtractSidebarCardHtml(html);

        var renderedAvatar = ExtractElementText(cardHtml, "sidebar-avatar");
        var renderedName = ExtractElementText(cardHtml, "sidebar-name");
        var renderedEmail = ExtractElementText(cardHtml, "sidebar-email");
        var renderedBadge = ExtractElementText(cardHtml, "sidebar-role-badge");

        renderedAvatar.Should().Be(expectedInitials);
        renderedName.Should().Be(expectedFullName);
        renderedName.Should().NotBe(expectedRole);
        renderedEmail.Should().Be(email);
        renderedBadge.Should().Be(expectedRole);

        // Full name must carry a title attribute for truncated display
        cardHtml.Should().Contain($"title=\"{expectedFullName}\"");

        // Role badge must appear strictly once inside the sidebar user card
        Regex.Matches(cardHtml, @"data-sidebar-role-badge").Count.Should().Be(1);
        Regex.Matches(cardHtml, $@"\b{Regex.Escape(expectedRole)}\b").Count.Should().Be(1);
    }

    [Fact]
    public async Task ClaimsPrincipalFactory_EmitsFullNameClaim_AndPrefersLinkedStudentName()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var scope = factory.Services.CreateScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var claimsFactory = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();

        var studentUser = await userManager.FindByEmailAsync(SimsDbInitializer.DemoStudentEmail);
        studentUser.Should().NotBeNull();

        // Even if ApplicationUser.FullName is corrupted to a role label, claims factory prefers linked StudentRecord
        studentUser!.FullName = "Student";
        await userManager.UpdateAsync(studentUser);

        var principal = await claimsFactory.CreateAsync(studentUser);
        principal.FindFirst(SimsClaimTypes.FullName)?.Value.Should().Be("Nguyễn Minh Khôi");
    }

    [Fact]
    public async Task IdempotentSeedBackfill_RepairsEmptyOrRoleNamedExistingUsers()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByEmailAsync(SimsDbInitializer.DemoAdminEmail);
            var teacher = await userManager.FindByEmailAsync(SimsDbInitializer.DemoTeacherEmail);
            var student = await userManager.FindByEmailAsync(SimsDbInitializer.DemoStudentEmail);

            admin!.FullName = "Admin";
            teacher!.FullName = "";
            student!.FullName = "Student";

            await userManager.UpdateAsync(admin);
            await userManager.UpdateAsync(teacher);
            await userManager.UpdateAsync(student);

            await SimsDbInitializer.InitializeAsync(scope.ServiceProvider, seedData: true);

            var repairedAdmin = await userManager.FindByEmailAsync(SimsDbInitializer.DemoAdminEmail);
            var repairedTeacher = await userManager.FindByEmailAsync(SimsDbInitializer.DemoTeacherEmail);
            var repairedStudent = await userManager.FindByEmailAsync(SimsDbInitializer.DemoStudentEmail);

            repairedAdmin!.FullName.Should().Be("System Administrator");
            repairedTeacher!.FullName.Should().Be("Trần Quang Minh");
            repairedStudent!.FullName.Should().Be("Nguyễn Minh Khôi");
        }
    }

    [Fact]
    public async Task EditProfile_UpdatesFullNameAndRefreshesSidebarImmediately_ForTeacherAndAdmin()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);

        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var profilePage = await client.GetStringAsync("/Account/Profile");
        var token = AuthTestHelper.ExtractAntiForgeryToken(profilePage);

        var postResp = await client.PostAsync("/Account/Profile", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Tran Quoc Bao"
        }));

        postResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterHtml = await postResp.Content.ReadAsStringAsync();
        var cardHtml = ExtractSidebarCardHtml(afterHtml);

        ExtractElementText(cardHtml, "sidebar-name").Should().Be("Tran Quoc Bao");
        ExtractElementText(cardHtml, "sidebar-avatar").Should().Be("TB");
        ExtractElementText(cardHtml, "sidebar-role-badge").Should().Be("Teacher");
        Regex.Matches(cardHtml, @"data-sidebar-role-badge").Count.Should().Be(1);
    }

    [Fact]
    public async Task StudentEditOwnRecord_SyncsSidebarNameAndInitialsImmediately()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);

        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var editPage = await client.GetStringAsync("/Students/Edit/SV2026001");
        var token = AuthTestHelper.ExtractAntiForgeryToken(editPage);

        var postResp = await client.PostAsync("/Students/Edit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["StudentId"] = "SV2026001",
            ["DepartmentId"] = "DEP-CS",
            ["FullName"] = "Nguyen Minh Anh",
            ["Email"] = SimsDbInitializer.DemoStudentEmail,
            ["Gpa"] = "3.85"
        }));

        postResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var dashHtml = await client.GetStringAsync("/Dashboard");
        var cardHtml = ExtractSidebarCardHtml(dashHtml);

        ExtractElementText(cardHtml, "sidebar-name").Should().Be("Nguyen Minh Anh");
        ExtractElementText(cardHtml, "sidebar-avatar").Should().Be("NA");
        ExtractElementText(cardHtml, "sidebar-role-badge").Should().Be("Student");
        Regex.Matches(cardHtml, @"\bStudent\b").Count.Should().Be(1);
    }

    [Fact]
    public async Task FallbackDisplayName_WhenFullNameMissing_UsesCapitalizedEmailPrefix_NeverRoleName()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "minh.le@sims.local",
                Email = "minh.le@sims.local",
                EmailConfirmed = true,
                FullName = "", // missing full name
                CreatedAtUtc = DateTime.UtcNow
            };
            var res = await userManager.CreateAsync(user, "Password123");
            res.Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, SimsRoles.Teacher);
        }

        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, "minh.le@sims.local", "Password123");

        var html = await client.GetStringAsync("/Dashboard");
        var cardHtml = ExtractSidebarCardHtml(html);

        ExtractElementText(cardHtml, "sidebar-name").Should().Be("Minh.le");
        ExtractElementText(cardHtml, "sidebar-name").Should().NotBe("Teacher");
        ExtractElementText(cardHtml, "sidebar-avatar").Should().Be("MI");
        ExtractElementText(cardHtml, "sidebar-role-badge").Should().Be("Teacher");
        Regex.Matches(cardHtml, @"\bTeacher\b").Count.Should().Be(1);
    }
}
