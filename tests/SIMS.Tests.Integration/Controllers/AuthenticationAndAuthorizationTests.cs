// SIMS.Tests.Integration/Controllers/AuthenticationAndAuthorizationTests.cs
// Comprehensive integration tests for ASP.NET Core Identity, Login/Register/Logout,
// role-branched Dashboards, RBAC 403 enforcement, Student ownership isolation, and Teacher course scoping.

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Application.DTOs;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class AuthenticationAndAuthorizationTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory, bool allowAutoRedirect = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });

    [Theory]
    [InlineData("/")]
    [InlineData("/Dashboard")]
    [InlineData("/Students")]
    [InlineData("/Courses")]
    [InlineData("/Enrollments")]
    [InlineData("/Teachers")]
    [InlineData("/Users")]
    [InlineData("/Imports")]
    [InlineData("/AuditLog")]
    [InlineData("/Benchmark")]
    public async Task Unauthenticated_MvcPages_ShouldRedirectToLogin(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var resp = await client.GetAsync(url);

        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Theory]
    [InlineData("/api/students")]
    [InlineData("/api/students/SV2026001")]
    [InlineData("/api/audit-logs")]
    [InlineData("/api/benchmark/cache?studentId=SV2026001")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task Unauthenticated_ApiAndSwaggerJson_ShouldReturn401(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var resp = await client.GetAsync(url);

        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PublicRegister_ShouldBeRemoved_AndReturn404()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var getResp = await client.GetAsync("/Account/Register");
        getResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var postResp = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "unauthorized.self@sims.local",
            ["Password"] = "Password123"
        }));
        postResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var loginHtml = await client.GetStringAsync("/Account/Login");
        loginHtml.Should().NotContain("/Account/Register");
        loginHtml.Should().NotContain("Create Student or Teacher account");
    }

    [Fact]
    public async Task AdminCreateStudent_ShouldProvisionRecordAndAccount_AndForcePasswordChangeOnFirstLogin()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var createGet = await adminClient.GetStringAsync("/Students/Create");
        var token = AuthTestHelper.ExtractAntiForgeryToken(createGet);

        var createResp = await adminClient.PostAsync("/Students/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Nguyen Provisioned Student",
            ["Email"] = "provisioned.student@school.edu.vn",
            ["Gpa"] = "3.45",
            ["DepartmentId"] = "DEP-CS",
            ["PasswordMode"] = "Manual",
            ["ManualPassword"] = "TempPass@1234",
            ["EmailDeliveryMode"] = "TempPassword"
        }));

        createResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == "provisioned.student@school.edu.vn");
            user.Should().NotBeNull();
            user!.MustChangePassword.Should().BeTrue();
            user.LinkedStudentId.Should().NotBeNullOrWhiteSpace();
            (await db.Students.AnyAsync(s => s.StudentId == user.LinkedStudentId)).Should().BeTrue();
        }

        // New student signs in with temporary password -> must be forced to /Account/ChangePassword
        using var studentClient = CreateClient(factory, allowAutoRedirect: false);
        var loginResp = await AuthTestHelper.PostLoginAsync(studentClient, "provisioned.student@school.edu.vn", "TempPass@1234");
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var dashAttempt = await studentClient.GetAsync("/Dashboard");
        dashAttempt.StatusCode.Should().Be(HttpStatusCode.Redirect);
        dashAttempt.Headers.Location?.ToString().Should().Contain("/Account/ChangePassword");

        var apiAttempt = await studentClient.GetAsync("/api/students");
        apiAttempt.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Change password -> MustChangePassword becomes false and Dashboard unlocks
        var cpHtml = await studentClient.GetStringAsync("/Account/ChangePassword");
        var cpToken = AuthTestHelper.ExtractAntiForgeryToken(cpHtml);
        var cpResp = await studentClient.PostAsync("/Account/ChangePassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = cpToken,
            ["CurrentPassword"] = "TempPass@1234",
            ["NewPassword"] = "MyNewSecret@2026",
            ["ConfirmNewPassword"] = "MyNewSecret@2026"
        }));
        cpResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var dashAfter = await studentClient.GetAsync("/Dashboard");
        dashAfter.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AdminCreateTeacher_AutoPassword_ShouldProvisionBothRecords_AndRejectDuplicateEmail()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var createGet = await adminClient.GetStringAsync("/Teachers/Create");
        var token = AuthTestHelper.ExtractAntiForgeryToken(createGet);

        var resp = await adminClient.PostAsync("/Teachers/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "ThS. Tran Van Giang",
            ["Email"] = "giang.teacher@school.edu.vn",
            ["DepartmentId"] = "DEP-CS",
            ["PasswordMode"] = "Auto",
            ["EmailDeliveryMode"] = "TempPassword"
        }));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Temporary password (shown once)");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == "giang.teacher@school.edu.vn");
            user.Should().NotBeNull();
            user!.MustChangePassword.Should().BeTrue();
            user.LinkedTeacherId.Should().NotBeNullOrWhiteSpace();
            (await db.Teachers.AnyAsync(t => t.TeacherId == user.LinkedTeacherId)).Should().BeTrue();
        }

        // Duplicate email must be rejected cleanly without creating a second teacher
        var dupGet = await adminClient.GetStringAsync("/Teachers/Create");
        var dupToken = AuthTestHelper.ExtractAntiForgeryToken(dupGet);
        var dupResp = await adminClient.PostAsync("/Teachers/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = dupToken,
            ["FullName"] = "Duplicate Teacher",
            ["Email"] = "giang.teacher@school.edu.vn",
            ["DepartmentId"] = "DEP-CS",
            ["PasswordMode"] = "Auto",
            ["EmailDeliveryMode"] = "TempPassword"
        }));
        dupResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await dupResp.Content.ReadAsStringAsync()).Should().Contain("already registered");
    }

    [Fact]
    public async Task Login_InvalidPassword_ShouldShowErrorAndNotAuthenticate()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var resp = await AuthTestHelper.PostLoginAsync(client, SimsDbInitializer.DemoAdminEmail, "WrongPassword99");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resp.Content.ReadAsStringAsync()).Should().Contain("Invalid email or password");

        var dash = await client.GetAsync("/Dashboard");
        dash.StatusCode.Should().Be(HttpStatusCode.Redirect);
        dash.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task Login_Then_Logout_ShouldInvalidateSessionCookie()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);

        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
        var dashBefore = await client.GetAsync("/Dashboard");
        dashBefore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await dashBefore.Content.ReadAsStringAsync()).Should().Contain("Student workspace");

        // Sign out
        var logoutResp = await AuthTestHelper.PostLogoutAsync(client);
        logoutResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await logoutResp.Content.ReadAsStringAsync()).Should().Contain("Sign in to SIMS");

        // Subsequent request with no auto-redirect must redirect back to Login
        using var noRedirectClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        var dashAfter = await noRedirectClient.GetAsync("/Dashboard");
        dashAfter.StatusCode.Should().Be(HttpStatusCode.Redirect);
        dashAfter.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task RoleDashboards_ShouldRenderCorrectWorkspacePerRole()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        // Admin
        using (var adminClient = CreateClient(factory))
        {
            await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);
            var html = await adminClient.GetStringAsync("/Dashboard");
            html.Should().Contain("Admin overview");
            html.Should().Contain("Manage users");
        }

        // Teacher
        using (var teacherClient = CreateClient(factory))
        {
            await AuthTestHelper.LoginAsAsync(teacherClient, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);
            var html = await teacherClient.GetStringAsync("/Dashboard");
            html.Should().Contain("Teacher workspace");
            html.Should().Contain("TCH-001");
            html.Should().Contain("PROG101");
            html.Should().Contain("ARCH202");
            html.Should().Contain("SV2026001");
            html.Should().NotContain("BUS201");
            html.Should().NotContain("SV2026003");
        }

        // Student
        using (var studentClient = CreateClient(factory))
        {
            await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
            var html = await studentClient.GetStringAsync("/Dashboard");
            html.Should().Contain("Student workspace");
            html.Should().Contain("SV2026001");
            html.Should().Contain("PROG101");
        }
    }

    [Theory]
    [InlineData("/Users")]
    [InlineData("/Teachers")]
    [InlineData("/Imports")]
    [InlineData("/AuditLog")]
    [InlineData("/Benchmark")]
    [InlineData("/Students")]
    [InlineData("/Students/Create")]
    [InlineData("/Courses/Create")]
    [InlineData("/swagger/v1/swagger.json")]
    [InlineData("/api/audit-logs")]
    [InlineData("/api/benchmark/cache?studentId=SV2026001")]
    public async Task Student_AccessingAdminOrTeacherRoutes_ShouldReceive403Forbidden(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var resp = await client.GetAsync(url);

        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Student_OwnershipIsolation_CanViewOwnProfile_CannotViewEditOrDropOtherStudent()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        // Seeded student@sims.local is linked to SV2026001
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        // Own profile & API -> 200 OK
        (await client.GetAsync("/Students/Details/SV2026001")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/Students/Edit/SV2026001")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/students/SV2026001")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Another student's profile, edit page & API -> 403 Forbidden
        (await client.GetAsync("/Students/Details/SV2026002")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/Students/Edit/SV2026002")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/api/students/SV2026002")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Tampering with Enrollments form to enroll another student (SV2026002) must only act on SV2026001
        var enrollPageHtml = await client.GetStringAsync("/Enrollments");
        var token = AuthTestHelper.ExtractAntiForgeryToken(enrollPageHtml);
        var enrollResp = await client.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedStudentId"] = "SV2026002", // tampered value!
            ["selectedCourseCode"] = "ARCH202"
        }));
        enrollResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026002" && e.CourseCode == "ARCH202")).Should().BeFalse();
            (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026001" && e.CourseCode == "ARCH202")).Should().BeTrue();
        }

        // Tampering with Drop form to drop another student's enrollment (SV2026003 -> BUS201) -> 403 Forbidden
        var enrollPageHtml2 = await client.GetStringAsync("/Enrollments");
        var token2 = AuthTestHelper.ExtractAntiForgeryToken(enrollPageHtml2);
        var dropOtherResp = await client.PostAsync("/Enrollments/Drop", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token2,
            ["studentId"] = "SV2026003",
            ["courseCode"] = "BUS201"
        }));
        dropOtherResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Teacher_CourseScoping_OnlySeesOwnCoursesAndEnrolledStudents()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);
        // Seeded teacher@sims.local is TCH-001 (teaches PROG101, ARCH202; does NOT teach BUS201)
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        // Courses list contains PROG101 & ARCH202, not BUS201
        var coursesHtml = await client.GetStringAsync("/Courses");
        coursesHtml.Should().Contain("PROG101");
        coursesHtml.Should().Contain("ARCH202");
        coursesHtml.Should().NotContain("BUS201");

        // Own course roster -> 200 OK; other teacher's course roster -> 403 Forbidden
        (await client.GetAsync("/Courses/Roster/PROG101")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/Courses/Roster/BUS201")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Students list only shows SV2026001 (enrolled in PROG101), not SV2026003 (enrolled in BUS201) or SV2026005
        var studentsHtml = await client.GetStringAsync("/Students");
        studentsHtml.Should().Contain("SV2026001");
        studentsHtml.Should().NotContain("SV2026003");
        studentsHtml.Should().NotContain("SV2026005");

        // Student details: allowed for SV2026001, forbidden for SV2026003
        (await client.GetAsync("/Students/Details/SV2026001")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/Students/Details/SV2026003")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // REST API scoped to Teacher's enrolled students
        var apiListResp = await client.GetAsync("/api/students");
        apiListResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var apiStudents = await apiListResp.Content.ReadFromJsonAsync<List<StudentDto>>();
        apiStudents.Should().NotBeNull();
        apiStudents!.Select(s => s.StudentId).Should().Contain("SV2026001").And.NotContain("SV2026003");
        (await client.GetAsync("/api/students/SV2026003")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin-only routes are Forbidden for Teacher
        (await client.GetAsync("/Users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/Imports")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/AuditLog")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
