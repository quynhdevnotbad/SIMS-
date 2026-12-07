// SIMS.Tests.Integration/Controllers/RegistrationPeriodAndOverrideTests.cs
// Integration tests for:
// - Registration period enforcement (GMT+7 inclusive boundaries, overlapping periods, department scope)
// - Student rejected outside open period (Enroll + Drop) and allowed inside open period
// - Student ownership isolation (cannot enroll or drop another student)
// - Admin enrolls outside open period & Admin eligibility override with mandatory reason -> AuditLog
// - Admin CRUD validation (EndDate < StartDate rejected) & AuditLog on Create/Edit/Toggle/Delete
// - Seed hygiene: zero real student ID SV2026001, 2 seeded periods, unified @sims.edu.vn email placeholders

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class RegistrationPeriodAndOverrideTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory, bool allowAutoRedirect = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });

    [Fact]
    public async Task Student_OutsideRegistrationPeriod_CannotEnrollOrDrop_AndSeesReadOnlyView()
    {
        // Freeze clock at 2026-04-10 (GMT+7) -> seed open period is [Apr 3 .. May 10], then advance clock to May 20 (outside all periods)
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var studentClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        // Move clock outside every seeded period
        clock.SetVietnamDate(2026, 5, 20, 10, 0);

        // 1. GET /Enrollments hides enrollment form and Drop buttons, shows closed notice
        var enrollHtml = await studentClient.GetStringAsync("/Enrollments");
        enrollHtml.Should().NotContain("name=\"selectedCourseCode\"");
        enrollHtml.Should().NotContain("/Enrollments/Drop");
        enrollHtml.Should().Contain("PROG101"); // still sees assigned course

        // 2. GET /Dashboard shows closed status and hides enroll/drop actions
        var dashHtml = await studentClient.GetStringAsync("/Dashboard");
        dashHtml.Should().NotContain("/Enrollments/Drop");

        // 3. Extract CSRF token from any page (e.g. sidebar logout form) and try forged POST /Enrollments/Enroll -> server rejects!
        var token = AuthTestHelper.ExtractAntiForgeryToken(enrollHtml);
        var postEnroll = await studentClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedCourseCode"] = "ARCH202"
        }));
        postEnroll.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrollRespHtml = await postEnroll.Content.ReadAsStringAsync();
        enrollRespHtml.Should().Contain("Hiện chưa trong đợt đăng ký khóa học");

        // 4. Try forged POST /Enrollments/Drop -> server rejects!
        var postDrop = await studentClient.PostAsync("/Enrollments/Drop", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["studentId"] = "SV2026001",
            ["courseCode"] = "PROG101"
        }));
        postDrop.StatusCode.Should().Be(HttpStatusCode.OK);
        var dropRespHtml = await postDrop.Content.ReadAsStringAsync();
        dropRespHtml.Should().Contain("Hiện chưa trong đợt đăng ký khóa học");

        // 5. Verify DB unchanged (still enrolled in PROG101, NOT enrolled in ARCH202)
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026001" && e.CourseCode == "ARCH202")).Should().BeFalse();
        (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026001" && e.CourseCode == "PROG101")).Should().BeTrue();
    }

    [Fact]
    public async Task Student_InsideRegistrationPeriod_InclusiveBoundaries_CanEnrollAndDropOwnCourse()
    {
        // Seed on 2026-04-10 -> open period is [-7, +30] = [2026-04-03, 2026-05-10] inclusive (GMT+7)
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 9, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var studentClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        // Test exact inclusive StartDate boundary (2026-04-03 00:05 GMT+7 -> 2026-04-02 17:05 UTC)
        clock.SetVietnamDate(2026, 4, 3, 0, 5);
        var enrollPage = await studentClient.GetStringAsync("/Enrollments");
        enrollPage.Should().Contain("name=\"selectedCourseCode\"");
        var token = AuthTestHelper.ExtractAntiForgeryToken(enrollPage);

        var enrollResp = await studentClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedCourseCode"] = "ARCH202"
        }));
        enrollResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026001" && e.CourseCode == "ARCH202")).Should().BeTrue();
        }

        // Test exact inclusive EndDate boundary (2026-05-10 23:55 GMT+7) -> Drop own enrollment succeeds
        clock.SetVietnamDate(2026, 5, 10, 23, 55);
        var afterEnrollHtml = await studentClient.GetStringAsync("/Enrollments");
        var dropToken = AuthTestHelper.ExtractAntiForgeryToken(afterEnrollHtml);
        var dropResp = await studentClient.PostAsync("/Enrollments/Drop", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = dropToken,
            ["studentId"] = "SV2026001",
            ["courseCode"] = "ARCH202"
        }));
        dropResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026001" && e.CourseCode == "ARCH202")).Should().BeFalse();
        }

        // One day past EndDate (2026-05-11 00:05 GMT+7) -> closed again
        clock.SetVietnamDate(2026, 5, 11, 0, 5);
        var closedHtml = await studentClient.GetStringAsync("/Enrollments");
        closedHtml.Should().NotContain("name=\"selectedCourseCode\"");
    }

    [Fact]
    public async Task OverlappingAndDepartmentScopedPeriods_ShouldEvaluateCorrectlyViaIClock()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 6, 15, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var scope = factory.Services.CreateScope();
        var periodService = scope.ServiceProvider.GetRequiredService<IRegistrationPeriodService>();

        // Disable seeded open period so we control exact periods
        var all = await periodService.GetAllAsync();
        foreach (var p in all.Where(x => x.IsEnabled))
        {
            await periodService.ToggleEnabledAsync(p.Id, "admin@sims.local");
        }

        // Add one disabled overlapping period and one enabled DEP-CS period covering 2026-06-10..2026-06-20
        await periodService.CreateAsync("Đợt tắt trùng lịch", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), false, null, "admin@sims.local");
        await periodService.CreateAsync("Đợt riêng Khoa CNTT", new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 20), true, "DEP-CS", "admin@sims.local");

        var csStatus = await periodService.GetStatusForStudentAsync("DEP-CS");
        csStatus.IsOpen.Should().BeTrue();
        csStatus.ActivePeriod!.Name.Should().Be("Đợt riêng Khoa CNTT");

        var busStatus = await periodService.GetStatusForStudentAsync("DEP-BUS");
        busStatus.IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Admin_CanEnrollOutsidePeriod_AndOverrideWithReasonLogsAudit()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);

        // Move clock OUTSIDE all open registration periods
        clock.SetVietnamDate(2026, 8, 1, 10, 0);

        using var adminClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var enrollHtml = await adminClient.GetStringAsync("/Enrollments");
        var token = AuthTestHelper.ExtractAntiForgeryToken(enrollHtml);

        // 1. Admin enrolls eligible student SV2026002 -> ARCH202 OUTSIDE registration period -> succeeds!
        var normalResp = await adminClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedStudentId"] = "SV2026002",
            ["selectedCourseCode"] = "ARCH202"
        }));
        normalResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Admin override WITHOUT reason for low-GPA student SV2026005 (GPA 1.65) -> ARCH202 -> rejected!
        var noReasonResp = await adminClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedStudentId"] = "SV2026005",
            ["selectedCourseCode"] = "ARCH202",
            ["allowOverride"] = "true",
            ["overrideReason"] = "   "
        }));
        noReasonResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await noReasonResp.Content.ReadAsStringAsync()).Should().Contain("Vui lòng nhập lý do ghi đè");

        // 3. Admin override WITH reason for SV2026005 (GPA 1.65) -> ARCH202 -> succeeds + AuditLog entry written!
        const string overrideReason = "Phòng Đào tạo phê duyệt học cải thiện theo đơn số 42/2026";
        var overrideResp = await adminClient.PostAsync("/Enrollments/Enroll", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["selectedStudentId"] = "SV2026005",
            ["selectedCourseCode"] = "ARCH202",
            ["allowOverride"] = "true",
            ["overrideReason"] = overrideReason
        }));
        overrideResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026002" && e.CourseCode == "ARCH202")).Should().BeTrue();
        (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026005" && e.CourseCode == "ARCH202")).Should().BeTrue();

        var overrideAudit = await db.AuditLogs
            .FirstOrDefaultAsync(a => a.EventType == "AdminEnrollmentOverride" && a.StudentId == "SV2026005" && a.CourseCode == "ARCH202");
        overrideAudit.Should().NotBeNull();
        overrideAudit!.Details.Should().Contain(SimsDbInitializer.DemoAdminEmail);
        overrideAudit.Details.Should().Contain(overrideReason);
    }

    [Fact]
    public async Task Admin_RegistrationPeriodsCrud_ValidatesDatesAndRecordsAuditLogs()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var adminClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(adminClient, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        // 1. Invalid date range (EndDate < StartDate) must be rejected
        var createPage = await adminClient.GetStringAsync("/RegistrationPeriods/Create");
        var createToken = AuthTestHelper.ExtractAntiForgeryToken(createPage);
        var invalidResp = await adminClient.PostAsync("/RegistrationPeriods/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = createToken,
            ["Name"] = "Đợt lỗi ngày",
            ["StartDate"] = "2026-05-20",
            ["EndDate"] = "2026-05-10",
            ["IsEnabled"] = "true"
        }));
        invalidResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await invalidResp.Content.ReadAsStringAsync()).Should().Contain("Ngày kết thúc không được trước ngày bắt đầu");

        // 2. Valid Create -> persists + writes RegistrationPeriodCreated AuditLog
        var validResp = await adminClient.PostAsync("/RegistrationPeriods/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = createToken,
            ["Name"] = "Đăng ký học kỳ hè 2026",
            ["StartDate"] = "2026-07-01",
            ["EndDate"] = "2026-07-15",
            ["IsEnabled"] = "true",
            ["DepartmentId"] = "DEP-CS"
        }));
        validResp.StatusCode.Should().Be(HttpStatusCode.OK);

        int createdId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var created = await db.RegistrationPeriods.FirstOrDefaultAsync(p => p.Name == "Đăng ký học kỳ hè 2026");
            created.Should().NotBeNull();
            createdId = created!.Id;
            (await db.AuditLogs.AnyAsync(a => a.EventType == "RegistrationPeriodCreated" && a.Details.Contains("Đăng ký học kỳ hè 2026"))).Should().BeTrue();
        }

        // 3. Announcement pre-fill from periodId
        var announceHtml = await adminClient.GetStringAsync($"/Announcements?periodId={createdId}");
        announceHtml.Should().Contain("Đăng ký học kỳ hè 2026");
        announceHtml.Should().Contain("01/07/2026");

        // 4. Toggle -> writes RegistrationPeriodToggled AuditLog
        var indexHtml = await adminClient.GetStringAsync("/RegistrationPeriods");
        var idxToken = AuthTestHelper.ExtractAntiForgeryToken(indexHtml);
        var toggleResp = await adminClient.PostAsync($"/RegistrationPeriods/Toggle/{createdId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = idxToken
        }));
        toggleResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Delete -> writes RegistrationPeriodDeleted AuditLog
        var deleteResp = await adminClient.PostAsync($"/RegistrationPeriods/Delete/{createdId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = idxToken
        }));
        deleteResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            (await db.RegistrationPeriods.AnyAsync(p => p.Id == createdId)).Should().BeFalse();
            (await db.AuditLogs.AnyAsync(a => a.EventType == "RegistrationPeriodToggled")).Should().BeTrue();
            (await db.AuditLogs.AnyAsync(a => a.EventType == "RegistrationPeriodDeleted")).Should().BeTrue();
        }
    }

    [Fact]
    public async Task Student_DuringOpenPeriod_CanOnlyModifyOwnEnrollments()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var studentClient = CreateClient(factory, allowAutoRedirect: true);
        await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var enrollHtml = await studentClient.GetStringAsync("/Enrollments");
        var token = AuthTestHelper.ExtractAntiForgeryToken(enrollHtml);

        // Attempt to drop another student's enrollment (SV2026003 -> BUS201) -> 403 Forbidden
        var dropOther = await studentClient.PostAsync("/Enrollments/Drop", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["studentId"] = "SV2026003",
            ["courseCode"] = "BUS201"
        }));
        dropOther.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Attempt to access Admin RegistrationPeriods -> 403 Forbidden
        var periodsResp = await studentClient.GetAsync("/RegistrationPeriods");
        periodsResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Enrollments.AnyAsync(e => e.StudentId == "SV2026003" && e.CourseCode == "BUS201")).Should().BeTrue();
    }

    [Fact]
    public async Task SeedDataAndPlaceholders_ShouldUseUnifiedStudentIdFormatNeutralPeriodsAndSingleEmailDomain()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        var legacyPrefix = "BH" + "0";
        var allStudentIds = await db.Students.Select(s => s.StudentId).ToListAsync();
        allStudentIds.Should().NotContain(id => id.StartsWith(legacyPrefix, StringComparison.OrdinalIgnoreCase));
        allStudentIds.Should().OnlyContain(id => Regex.IsMatch(id, @"^SV\d{4}\d{3,}$"));

        // 2 neutral seeded registration periods relative to IClock ([-7..+30] open, ending -7 closed)
        var periodService = scope.ServiceProvider.GetRequiredService<IRegistrationPeriodService>();
        var periods = await periodService.GetAllAsync();
        periods.Should().HaveCount(2);

        var openPeriod = periods.Single(p => p.Name == "Đăng ký khóa học đợt 1");
        openPeriod.IsCurrentlyOpen.Should().BeTrue();
        openPeriod.StartDate.Should().Be(new DateOnly(2026, 4, 3));
        openPeriod.EndDate.Should().Be(new DateOnly(2026, 5, 10));

        var closedPeriod = periods.Single(p => p.Name == "Đăng ký khóa học đợt 2");
        closedPeriod.IsCurrentlyOpen.Should().BeFalse();
        closedPeriod.EndDate.Should().Be(new DateOnly(2026, 4, 3));

        // Locate project root
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "SIMS.Web", "Views")))
            dir = dir.Parent;
        dir.Should().NotBeNull();

        // Zero legacy prefix anywhere across src/, tests/, docs/ (excluding Migrations/bin/obj)
        var scanRoots = new[] { "src", "tests", "docs" }
            .Select(folder => Path.Combine(dir!.FullName, folder))
            .Where(Directory.Exists);
        var legacyHits = new List<string>();
        foreach (var root in scanRoots)
        {
            foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (File.ReadAllText(file).Contains(legacyPrefix, StringComparison.OrdinalIgnoreCase))
                    legacyHits.Add(file);
            }
        }
        legacyHits.Should().BeEmpty("legacy student ID prefix must not exist outside EF migration history");

        // All email placeholders across Views use @sims.edu.vn exclusively
        var viewsDir = Path.Combine(dir!.FullName, "src", "SIMS.Web", "Views");
        var emailDomainRegex = new Regex(@"[a-zA-Z0-9._%+-]+@([a-zA-Z0-9.-]+\.[a-zA-Z]{2,})", RegexOptions.IgnoreCase);
        var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(viewsDir, "*.cshtml", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(file))
            {
                if (!line.Contains("placeholder=", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (Match em in emailDomainRegex.Matches(line))
                {
                    domains.Add(em.Groups[1].Value);
                }
            }
        }

        domains.Should().ContainSingle().Which.Should().Be("sims.edu.vn");
    }

    [Fact]
    public async Task AdminProvisioning_AutoGeneratedStudentId_MatchesUnifiedSvYearSequenceFormatWithoutCollision()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var scope = factory.Services.CreateScope();
        var provisioning = scope.ServiceProvider.GetRequiredService<IAdminProvisioningService>();

        var first = await provisioning.CreateStudentWithAccountAsync(new AdminCreateStudentRequest(
            StudentId: null,
            FullName: "Đỗ Gia Huy",
            Email: "huy.dg@sims.edu.vn",
            Gpa: 3.4,
            DepartmentId: "DEP-CS",
            PasswordMode: "Auto",
            ManualPassword: null,
            EmailDeliveryMode: "TempPassword",
            AdminEmail: SimsDbInitializer.DemoAdminEmail));

        var second = await provisioning.CreateStudentWithAccountAsync(new AdminCreateStudentRequest(
            StudentId: "",
            FullName: "Ngô Khánh Linh",
            Email: "linh.nk@sims.edu.vn",
            Gpa: 3.6,
            DepartmentId: "DEP-BUS",
            PasswordMode: "Auto",
            ManualPassword: null,
            EmailDeliveryMode: "TempPassword",
            AdminEmail: SimsDbInitializer.DemoAdminEmail));

        first.Success.Should().BeTrue();
        second.Success.Should().BeTrue();
        first.RecordId.Should().Be("SV2026006");
        second.RecordId.Should().Be("SV2026007");
    }

    [Fact]
    public async Task SeedInitializer_IsIdempotentOnExistingDb_AndCleansLegacyDemoLabels()
    {
        var clock = new MutableFakeClock();
        clock.SetVietnamDate(2026, 4, 10, 10, 0);

        using var factory = new SimsWebApplicationFactory(seedData: true, customClock: clock);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        // Simulate legacy labels on an existing DB
        var s5 = await db.Students.FirstAsync(s => s.StudentId == "SV2026005");
        s5.FullName = "Low GPA Demo";
        var p1 = await db.RegistrationPeriods.FirstAsync(p => p.Name == "Đăng ký khóa học đợt 1");
        p1.Name = "Đăng ký học kỳ mùa xuân 2026";
        await db.SaveChangesAsync();

        // Re-run InitializeAsync twice -> must be idempotent with zero duplicates and clean legacy labels
        await SimsDbInitializer.InitializeAsync(scope.ServiceProvider, seedData: true);
        await SimsDbInitializer.InitializeAsync(scope.ServiceProvider, seedData: true);

        (await db.Students.CountAsync()).Should().Be(5);
        (await db.RegistrationPeriods.CountAsync()).Should().Be(2);
        (await db.Students.AsNoTracking().FirstAsync(s => s.StudentId == "SV2026005")).FullName.Should().Be("Vũ Minh Đức");
        (await db.RegistrationPeriods.AsNoTracking().AnyAsync(p => p.Name == "Đăng ký khóa học đợt 1")).Should().BeTrue();
        (await db.RegistrationPeriods.AsNoTracking().AnyAsync(p => p.Name == "Đăng ký khóa học đợt 2")).Should().BeTrue();
    }
}
