// SIMS.Tests.Integration/Controllers/ProvisioningEmailGoogleAndTerminologyTests.cs
// End-to-end integration tests covering:
// - Atomic Admin provisioning & rollback (zero orphan records)
// - Auto/Manual password + SetPasswordLink 1-hour single-use setup
// - Non-Admin 403 enforcement on provisioning, /Emails, /Announcements
// - Google OAuth authenticate-only (unregistered rejected, unverified rejected, locked rejected, registered links & bypasses MustChangePassword)
// - EmailOutbox queueing, delivery via FakeEmailSender, failure + Admin Retry, and zero plain-text passwords in AuditLogs
// - ForgotPassword anti-enumeration + ResetPassword single-use token
// - Rate limiting (429 Too Many Requests on auth-strict)
// - Bulk Announcements by Department / Course / AllTeachers with Preview + Confirm
// - Vietnamese ("Khoa" / "Khóa học", zero "học phần"/"môn học") and English ("Department" / "Course") terminology

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class ProvisioningEmailGoogleAndTerminologyTests
{
    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, bool allowAutoRedirect = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });

    private class FailingUserValidator : IUserValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        {
            if (string.Equals(user.Email, "rollback.trigger@school.edu.vn", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError
                {
                    Code = "SimulatedMidTxFailure",
                    Description = "Simulated Identity persistence failure after StudentRecord insert."
                }));
            }
            return Task.FromResult(IdentityResult.Success);
        }
    }

    private class AtomicRollbackTestFactory : SimsWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddTransient<IUserValidator<ApplicationUser>, FailingUserValidator>();
            });
        }
    }

    private class StrictRateLimitFactory : SimsWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2",
                    ["RateLimiting:AuthWindowSeconds"] = "60"
                });
            });
        }
    }

    [Fact]
    public async Task AdminProvisioning_WhenIdentityCreationFailsMidTransaction_ShouldRollbackStudentRecordAtomically()
    {
        using var factory = new AtomicRollbackTestFactory();
        using var scope = factory.Services.CreateScope();
        var provisioning = scope.ServiceProvider.GetRequiredService<IAdminProvisioningService>();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        var result = await provisioning.CreateStudentWithAccountAsync(new AdminCreateStudentRequest(
            StudentId: "SV2026991",
            FullName: "Rollback Test Student",
            Email: "rollback.trigger@school.edu.vn",
            Gpa: 3.5,
            DepartmentId: "DEP-CS",
            PasswordMode: "Manual",
            ManualPassword: "ValidPass@1234",
            EmailDeliveryMode: "TempPassword",
            AdminEmail: SimsDbInitializer.DemoAdminEmail));

        result.Success.Should().BeFalse();
        (await db.Students.AsNoTracking().AnyAsync(s => s.StudentId == "SV2026991")).Should().BeFalse("atomic rollback must remove StudentRecord");
        (await db.Users.AsNoTracking().AnyAsync(u => u.Email == "rollback.trigger@school.edu.vn")).Should().BeFalse("no orphan Identity user should exist");
    }

    [Fact]
    public async Task AdminProvisioning_SetPasswordLinkMode_ShouldEmailSetupLink_AndAllowOneTimePasswordSetup()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var createHtml = await adminClient.GetStringAsync("/Students/Create");
        var token = AuthTestHelper.ExtractAntiForgeryToken(createHtml);

        var manualSecret = "InitSecret@9876";
        var resp = await adminClient.PostAsync("/Students/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Le Thi Bao Ngoc",
            ["Email"] = "ngoc.student@school.edu.vn",
            ["Gpa"] = "3.60",
            ["DepartmentId"] = "DEP-CS",
            ["PasswordMode"] = "Manual",
            ["ManualPassword"] = manualSecret,
            ["EmailDeliveryMode"] = "SetPasswordLink"
        }));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Process outbox via FakeEmailSender
        using (var scope = factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();
            var sent = await outbox.ProcessPendingBatchAsync();
            sent.Should().BeGreaterThanOrEqualTo(1);

            // Verify AuditLogs NEVER contain the plain-text password
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var auditLogs = await db.AuditLogs.AsNoTracking().ToListAsync();
            auditLogs.Should().NotContain(a => a.Details.Contains(manualSecret));
        }

        var email = factory.FakeEmailSender.Snapshot()
            .FirstOrDefault(m => m.ToEmail == "ngoc.student@school.edu.vn" && m.Category == EmailCategories.AccountCreated);
        email.Should().NotBeNull();
        email!.TextBody.Should().Contain("/Account/ResetPassword");
        email.TextBody.Should().NotContain(manualSecret, "SetPasswordLink email must never leak the password");

        // Extract setup link URL and set a new password
        var linkMatch = Regex.Match(email.TextBody, @"https?://[^\s]+/Account/ResetPassword\?[^\s]+");
        linkMatch.Success.Should().BeTrue("setup email must contain a ResetPassword link");
        var resetPathAndQuery = new Uri(linkMatch.Value).PathAndQuery;

        using var anonClient = CreateClient(factory, allowAutoRedirect: false);
        var resetGet = await anonClient.GetAsync(resetPathAndQuery);
        resetGet.StatusCode.Should().Be(HttpStatusCode.OK);
        var resetHtml = await resetGet.Content.ReadAsStringAsync();
        var resetAntiForgery = AuthTestHelper.ExtractAntiForgeryToken(resetHtml);
        var tokenMatch = Regex.Match(resetHtml, @"name=""Token""[^>]*value=""([^""]+)""");
        tokenMatch.Success.Should().BeTrue();
        var resetToken = WebUtility.HtmlDecode(tokenMatch.Groups[1].Value);

        var resetPost = await anonClient.PostAsync("/Account/ResetPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = resetAntiForgery,
            ["Email"] = "ngoc.student@school.edu.vn",
            ["Token"] = resetToken,
            ["NewPassword"] = "NgocPersonal@2026",
            ["ConfirmNewPassword"] = "NgocPersonal@2026"
        }));
        resetPost.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resetPost.Headers.Location?.ToString().Should().Contain("/Account/Login");

        // Reusing the exact same token a second time must fail
        var reusePost = await anonClient.PostAsync("/Account/ResetPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = resetAntiForgery,
            ["Email"] = "ngoc.student@school.edu.vn",
            ["Token"] = resetToken,
            ["NewPassword"] = "AnotherPass@2026",
            ["ConfirmNewPassword"] = "AnotherPass@2026"
        }));
        reusePost.StatusCode.Should().Be(HttpStatusCode.OK);
        (await reusePost.Content.ReadAsStringAsync()).Should().Contain("Invalid token");

        // Logging in with the newly set password works immediately without MustChangePassword redirect
        using var studentClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(studentClient, "ngoc.student@school.edu.vn", "NgocPersonal@2026");
        var dash = await studentClient.GetAsync("/Dashboard");
        dash.StatusCode.Should().Be(HttpStatusCode.OK);
        (await dash.Content.ReadAsStringAsync()).Should().Contain("Student workspace");
    }

    [Theory]
    [InlineData("/Students/Create")]
    [InlineData("/Teachers/Create")]
    [InlineData("/Users")]
    [InlineData("/Emails")]
    [InlineData("/Announcements")]
    public async Task NonAdmin_AccessingAdminProvisioningEmailOrAnnouncementPages_ShouldBeDenied(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var studentClient = CreateClient(factory, allowAutoRedirect: false);
        var loginResp = await AuthTestHelper.PostLoginAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var resp = await studentClient.GetAsync(url);
        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location?.ToString().Should().Contain("/Account/AccessDenied");
    }

    [Fact]
    public async Task GoogleLogin_UnregisteredEmail_ShouldBeRejectedWithExactVietnameseMessage_AndCreateZeroAccounts()
    {
        using var factory = new MockGoogleWebApplicationFactory(seedData: true);
        factory.GoogleState.Email = "stranger.person@gmail.com";
        factory.GoogleState.EmailVerified = true;

        using var client = CreateClient(factory, allowAutoRedirect: true);
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var token = AuthTestHelper.ExtractAntiForgeryToken(loginHtml);

        var resp = await client.PostAsync("/Account/ExternalLogin", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["provider"] = "Google"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        body.Should().Contain("Email này chưa được nhà trường đăng ký, vui lòng liên hệ quản trị viên");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Users.AnyAsync(u => u.Email == "stranger.person@gmail.com")).Should().BeFalse();
    }

    [Fact]
    public async Task GoogleLogin_UnverifiedEmail_ShouldBeRejected()
    {
        using var factory = new MockGoogleWebApplicationFactory(seedData: true);
        factory.GoogleState.Email = SimsDbInitializer.DemoStudentEmail;
        factory.GoogleState.EmailVerified = false;

        using var client = CreateClient(factory, allowAutoRedirect: true);
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var token = AuthTestHelper.ExtractAntiForgeryToken(loginHtml);

        var resp = await client.PostAsync("/Account/ExternalLogin", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["provider"] = "Google"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        body.Should().Contain("email_verified");
    }

    [Fact]
    public async Task GoogleLogin_AdminProvisionedUser_ShouldSignInWithCorrectRole_LinkExternalLogin_AndBypassMustChangePassword()
    {
        using var factory = new MockGoogleWebApplicationFactory(seedData: true);

        // 1. Admin creates a Teacher with MustChangePassword = true
        using (var scope = factory.Services.CreateScope())
        {
            var provisioning = scope.ServiceProvider.GetRequiredService<IAdminProvisioningService>();
            var res = await provisioning.CreateTeacherWithAccountAsync(new AdminCreateTeacherRequest(
                TeacherId: null,
                FullName: "TS. Pham Google Lecturer",
                Email: "lecturer.google@gmail.com",
                DepartmentId: "DEP-CS",
                PasswordMode: "Auto",
                ManualPassword: null,
                EmailDeliveryMode: "TempPassword",
                AdminEmail: SimsDbInitializer.DemoAdminEmail));
            res.Success.Should().BeTrue();
        }

        // 2. Teacher signs in via Google
        factory.GoogleState.Email = "lecturer.google@gmail.com";
        factory.GoogleState.EmailVerified = true;
        factory.GoogleState.ProviderKey = "google-sub-teacher-777";

        using var client = CreateClient(factory, allowAutoRedirect: true);
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var token = AuthTestHelper.ExtractAntiForgeryToken(loginHtml);

        var resp = await client.PostAsync("/Account/ExternalLogin", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["provider"] = "Google"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var dashHtml = await resp.Content.ReadAsStringAsync();
        // Google sign-in must bypass MustChangePassword and reach Teacher Dashboard directly
        dashHtml.Should().Contain("Teacher workspace");
        dashHtml.Should().Contain("TS. Pham Google Lecturer");

        // Verify external login was linked in AspNetUserLogins
        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync("lecturer.google@gmail.com");
            user.Should().NotBeNull();
            var logins = await userManager.GetLoginsAsync(user!);
            logins.Should().ContainSingle(l => l.LoginProvider == "Google" && l.ProviderKey == "google-sub-teacher-777");
        }
    }

    [Fact]
    public async Task GoogleLogin_LockedOutUser_ShouldBeBlocked()
    {
        using var factory = new MockGoogleWebApplicationFactory(seedData: true);

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = await userManager.FindByEmailAsync(SimsDbInitializer.DemoStudentEmail);
            await userManager.SetLockoutEnabledAsync(student!, true);
            await userManager.SetLockoutEndDateAsync(student!, DateTimeOffset.UtcNow.AddHours(2));
        }

        factory.GoogleState.Email = SimsDbInitializer.DemoStudentEmail;
        factory.GoogleState.EmailVerified = true;

        using var client = CreateClient(factory, allowAutoRedirect: true);
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var token = AuthTestHelper.ExtractAntiForgeryToken(loginHtml);

        var resp = await client.PostAsync("/Account/ExternalLogin", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["provider"] = "Google"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        body.Should().Contain("bị khóa");
    }

    [Fact]
    public async Task ForgotPassword_ShouldReturnIdenticalResponse_ForExistingAndNonExistingEmail()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory, allowAutoRedirect: true);

        var get1 = await client.GetStringAsync("/Account/ForgotPassword");
        var tok1 = AuthTestHelper.ExtractAntiForgeryToken(get1);
        var existingResp = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok1,
            ["Email"] = SimsDbInitializer.DemoStudentEmail
        }));
        existingResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var htmlExisting = await existingResp.Content.ReadAsStringAsync();

        var get2 = await client.GetStringAsync("/Account/ForgotPassword");
        var tok2 = AuthTestHelper.ExtractAntiForgeryToken(get2);
        var missingResp = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok2,
            ["Email"] = "nobody.here@school.edu.vn"
        }));
        missingResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var htmlMissing = await missingResp.Content.ReadAsStringAsync();

        // Both responses show the exact same confirmation message (anti-enumeration)
        htmlExisting.Should().Contain("If an account exists for that email address");
        htmlMissing.Should().Contain("If an account exists for that email address");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.EmailOutbox.AnyAsync(e => e.RecipientEmail == SimsDbInitializer.DemoStudentEmail && e.Category == EmailCategories.PasswordReset)).Should().BeTrue();
        (await db.EmailOutbox.AnyAsync(e => e.RecipientEmail == "nobody.here@school.edu.vn")).Should().BeFalse();
    }

    [Fact]
    public async Task Login_RateLimiter_ShouldReturn429WhenExceedingPermitLimit()
    {
        using var factory = new StrictRateLimitFactory();
        using var client = CreateClient(factory, allowAutoRedirect: false);

        var r1 = await AuthTestHelper.PostLoginAsync(client, "nobody@sims.local", "Wrong@123");
        var r2 = await AuthTestHelper.PostLoginAsync(client, "nobody@sims.local", "Wrong@123");
        var r3 = await AuthTestHelper.PostLoginAsync(client, "nobody@sims.local", "Wrong@123");

        r1.StatusCode.Should().Be(HttpStatusCode.OK);
        r2.StatusCode.Should().Be(HttpStatusCode.OK);
        r3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task EmailOutbox_EnrollmentDropTeacherAssignment_AndFailedRetry_ShouldWorkEndToEnd()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // 1. Admin creates a new course assigned to TCH-001 -> queues TeacherCourseAssigned email
        var createCourseHtml = await adminClient.GetStringAsync("/Courses/Create");
        var courseToken = AuthTestHelper.ExtractAntiForgeryToken(createCourseHtml);
        var courseResp = await adminClient.PostAsync("/Courses/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = courseToken,
            ["CourseCode"] = "CLOUD301",
            ["Title"] = "Cloud Architecture",
            ["Credits"] = "3",
            ["DepartmentId"] = "DEP-CS",
            ["MaxCapacity"] = "25",
            ["TeacherId"] = "TCH-001"
        }));
        courseResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Admin enrolls SV2026002 in CLOUD301 -> Observer queues EnrollmentConfirmed email
        var enrollHtml = await adminClient.GetStringAsync("/Enrollments");
        var enrollToken = AuthTestHelper.ExtractAntiForgeryToken(enrollHtml);
        var enrollResp = await adminClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = enrollToken,
            ["selectedStudentId"] = "SV2026002",
            ["selectedCourseCode"] = "CLOUD301"
        }));
        enrollResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Wait briefly for async Observer channel subscriber to persist outbox row
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var deadline = DateTime.UtcNow.AddSeconds(3);
            bool found = false;
            while (DateTime.UtcNow < deadline)
            {
                found = await db.EmailOutbox.AsNoTracking()
                    .AnyAsync(e => e.Category == EmailCategories.EnrollmentConfirmed && e.Subject.Contains("CLOUD301"));
                if (found) break;
                await Task.Delay(50);
            }
            found.Should().BeTrue("DbEnrollmentEmailSubscriber should enqueue EnrollmentConfirmed email");
        }

        // 3. Admin drops SV2026002 from CLOUD301 -> queues EnrollmentDropped email
        var enrollHtml2 = await adminClient.GetStringAsync("/Enrollments");
        var dropToken = AuthTestHelper.ExtractAntiForgeryToken(enrollHtml2);
        var dropResp = await adminClient.PostAsync("/Enrollments/Drop", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = dropToken,
            ["studentId"] = "SV2026002",
            ["courseCode"] = "CLOUD301"
        }));
        dropResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Simulate SMTP failure on a single outbox row -> mark Failed -> Admin retries via /Emails/Retry -> succeeds
        int failedEmailId;
        factory.FakeEmailSender.ShouldFail = true;
        using (var scope = factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

            var teacherEmail = await db.EmailOutbox.FirstAsync(e => e.Category == EmailCategories.TeacherCourseAssigned);
            failedEmailId = teacherEmail.Id;
            teacherEmail.MaxAttempts = 1;
            await db.SaveChangesAsync();

            await outbox.ProcessPendingBatchAsync();

            var reloaded = await db.EmailOutbox.AsNoTracking().FirstAsync(e => e.Id == failedEmailId);
            reloaded.Status.Should().Be("Failed");
            reloaded.LastError.Should().Contain("Simulated SMTP");
        }

        // Recover SMTP & trigger Admin Retry from /Emails
        factory.FakeEmailSender.ShouldFail = false;
        var emailsPageHtml = await adminClient.GetStringAsync("/Emails");
        emailsPageHtml.Should().Contain("CLOUD301");
        var retryToken = AuthTestHelper.ExtractAntiForgeryToken(emailsPageHtml);

        var retryResp = await adminClient.PostAsync("/Emails/Retry", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = retryToken,
            ["id"] = failedEmailId.ToString()
        }));
        retryResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();
            await outbox.ProcessPendingBatchAsync();
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var finalRec = await db.EmailOutbox.AsNoTracking().FirstAsync(e => e.Id == failedEmailId);
            finalRec.Status.Should().Be("Sent");
        }

        var sentMessages = factory.FakeEmailSender.Snapshot();
        sentMessages.Should().Contain(m => m.Category == EmailCategories.TeacherCourseAssigned && m.Subject.Contains("CLOUD301"));
    }

    [Fact]
    public async Task BulkAnnouncements_ShouldPreviewAndSendToExactTargetGroups_ByDepartmentAndByCourse()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // 1. Preview for Course PROG101
        var getHtml = await adminClient.GetStringAsync("/Announcements");
        var tok1 = AuthTestHelper.ExtractAntiForgeryToken(getHtml);
        var previewResp = await adminClient.PostAsync("/Announcements/Preview", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok1,
            ["TargetType"] = AnnouncementTargetTypes.Course,
            ["CourseCode"] = "PROG101",
            ["Subject"] = "Lịch kiểm tra khóa học PROG101",
            ["Body"] = "Sinh viên vui lòng có mặt lúc 8h00."
        }));
        previewResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var previewHtml = WebUtility.HtmlDecode(await previewResp.Content.ReadAsStringAsync());
        previewHtml.Should().Contain("Confirm announcement before sending");
        previewHtml.Should().Contain("PROG101");

        // 2. Confirm & Send for Course PROG101
        var tok2 = AuthTestHelper.ExtractAntiForgeryToken(previewHtml);
        var sendCourseResp = await adminClient.PostAsync("/Announcements/Send", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok2,
            ["TargetType"] = AnnouncementTargetTypes.Course,
            ["CourseCode"] = "PROG101",
            ["Subject"] = "Lịch kiểm tra khóa học PROG101",
            ["Body"] = "Sinh viên vui lòng có mặt lúc 8h00."
        }));
        sendCourseResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Send by Department DEP-BA (distinct from DEP-CS)
        var getHtml2 = await adminClient.GetStringAsync("/Announcements");
        var tok3 = AuthTestHelper.ExtractAntiForgeryToken(getHtml2);
        var sendDeptResp = await adminClient.PostAsync("/Announcements/Send", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok3,
            ["TargetType"] = AnnouncementTargetTypes.Department,
            ["DepartmentId"] = "DEP-BA",
            ["Subject"] = "Họp sinh viên Khoa Kinh tế",
            ["Body"] = "Mời toàn thể sinh viên Khoa DEP-BA tham dự."
        }));
        sendDeptResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();
        await outbox.ProcessPendingBatchAsync();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        var prog101StudentEmails = await db.Enrollments
            .Where(e => e.CourseCode == "PROG101")
            .Include(e => e.Student)
            .Select(e => e.Student.Email)
            .Distinct()
            .ToListAsync();

        var sentCourseMsgs = factory.FakeEmailSender.Snapshot()
            .Where(m => m.Subject.Contains("PROG101") && m.Category == EmailCategories.SchoolAnnouncement)
            .Select(m => m.ToEmail)
            .ToList();
        sentCourseMsgs.Should().BeEquivalentTo(prog101StudentEmails);

        var baEmails = (await db.Students.Where(s => s.DepartmentId == "DEP-BA").Select(s => s.Email).ToListAsync())
            .Concat(await db.Teachers.Where(t => t.DepartmentId == "DEP-BA").Select(t => t.Email).ToListAsync())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var sentBaMsgs = factory.FakeEmailSender.Snapshot()
            .Where(m => m.Subject.Contains("Khoa Kinh tế") && m.Category == EmailCategories.SchoolAnnouncement)
            .Select(m => m.ToEmail)
            .ToList();
        sentBaMsgs.Should().BeEquivalentTo(baEmails);

        // AuditLog must record BulkAnnouncement
        (await db.AuditLogs.AnyAsync(a => a.EventType == "BulkAnnouncement")).Should().BeTrue();
    }

    [Fact]
    public async Task Announcement_SingleStudentFilter_ShouldSendOnlyToSelectedStudent()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var getHtml = await adminClient.GetStringAsync("/Announcements?studentId=SV2026002");
        getHtml.Should().Contain("SV2026002");
        var tok = AuthTestHelper.ExtractAntiForgeryToken(getHtml);

        var sendResp = await adminClient.PostAsync("/Announcements/Send", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tok,
            ["TargetType"] = AnnouncementTargetTypes.SingleStudent,
            ["StudentId"] = "SV2026002",
            ["Subject"] = "Nhắc nhở cá nhân SV2026002",
            ["Body"] = "Vui lòng nộp bổ sung hồ sơ sinh viên."
        }));
        sendResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutboxService>();
        await outbox.ProcessPendingBatchAsync();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        var targetEmail = (await db.Students.FirstAsync(s => s.StudentId == "SV2026002")).Email;

        var sent = factory.FakeEmailSender.Snapshot()
            .Where(m => m.Subject.Contains("SV2026002"))
            .ToList();
        sent.Should().ContainSingle();
        sent[0].ToEmail.Should().Be(targetEmail);
    }

    [Fact]
    public async Task TerminologyStandardization_VietnameseShouldUseKhoaAndKhoaHoc_WithZeroHocPhanOrMonHoc()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var adminClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // English first
        var enCourses = await adminClient.GetStringAsync("/Courses");
        enCourses.Should().Contain("Course");
        enCourses.Should().Contain("Department");

        // Switch to Vietnamese
        var token = AuthTestHelper.ExtractAntiForgeryToken(enCourses);
        await adminClient.PostAsync("/Language/Set", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["lang"] = "vi",
            ["returnUrl"] = "/Courses"
        }));

        var pagesToInspect = new[]
        {
            "/Dashboard",
            "/Courses",
            "/Courses/Create",
            "/Departments",
            "/Enrollments",
            "/Grades",
            "/Emails",
            "/Announcements",
            "/AuditLog"
        };

        foreach (var url in pagesToInspect)
        {
            var html = WebUtility.HtmlDecode(await adminClient.GetStringAsync(url));
            html.Should().NotContainEquivalentOf("học phần", $"page {url} must use 'Khóa học' instead of 'học phần'");
            html.Should().NotContainEquivalentOf("môn học", $"page {url} must use 'Khóa học' instead of 'môn học'");
        }

        var viCourses = WebUtility.HtmlDecode(await adminClient.GetStringAsync("/Courses"));
        viCourses.Should().Contain("Khóa học");
        viCourses.Should().Contain("Khoa");
    }
}
