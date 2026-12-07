// SIMS.Tests.Integration/Controllers/ScalabilityIntegrationTests.cs
// Verifies DB-level pagination (Skip/Take), sorting, streaming CSV export, 10k sample download, and 10k streaming CSV import.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class ScalabilityIntegrationTests
{
    private static async Task<HttpClient> CreateAdminClientAsync(SimsWebApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);
        return client;
    }

    [Fact]
    public async Task Students_ServerSidePagination_AndSorting_ShouldReturnExactPageAndTotalCount()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        // Insert 40 additional students (total 45)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            for (int i = 1; i <= 40; i++)
            {
                db.Students.Add(new StudentRecord
                {
                    StudentId = $"SV2025{i:D3}",
                    FullName = $"Paged Student {i:D2}",
                    Email = $"paged{i}@sims.local",
                    Gpa = Math.Round(2.0 + (i % 20) * 0.1, 2),
                    DepartmentId = i % 2 == 0 ? "DEP-CS" : "DEP-BUS",
                    EnrollmentDate = DateTime.UtcNow
                });
            }
            await db.SaveChangesAsync();
        }

        using var client = await CreateAdminClientAsync(factory);

        // Page 1 (20 rows)
        var p1Html = await client.GetStringAsync("/Students?page=1&pageSize=20&sortBy=studentId&sortDir=asc");
        p1Html.Should().Contain("Showing 1-20 of 45");
        p1Html.Should().Contain("Page 1 of 3");
        p1Html.Should().Contain("SV2025001");
        p1Html.Should().NotContain("SV2026002");

        // Page 3 (remaining 5 rows: SV2026001..SV2026005)
        var p3Html = await client.GetStringAsync("/Students?page=3&pageSize=20&sortBy=studentId&sortDir=asc");
        p3Html.Should().Contain("Showing 41-45 of 45");
        p3Html.Should().Contain("Page 3 of 3");
        p3Html.Should().Contain("SV2026002");
        p3Html.Should().NotContain("SV2025001");
    }

    [Fact]
    public async Task AuditLog_ServerSidePagination_ShouldReturnExactPageAndTotalCount()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            for (int i = 1; i <= 25; i++)
            {
                db.AuditLogs.Add(new AuditLogRecord
                {
                    Timestamp = DateTime.UtcNow.AddMinutes(-i),
                    EventType = "CourseEnrollment",
                    StudentId = "SV2026001",
                    StudentName = "Demo Student",
                    CourseCode = "PROG101",
                    CourseTitle = "Applied Programming",
                    Details = $"Audit entry {i}"
                });
            }
            await db.SaveChangesAsync();
        }

        using var client = await CreateAdminClientAsync(factory);
        var p1 = await client.GetStringAsync("/AuditLog?page=1&pageSize=20");
        p1.Should().Contain("Page 1 of 2");
        p1.Should().Contain("26 total");

        var p2 = await client.GetStringAsync("/AuditLog?page=2&pageSize=20");
        p2.Should().Contain("Page 2 of 2");
    }

    [Fact]
    public async Task ExportCsv_StudentsAndCourseRoster_ShouldStreamValidCsv_AndEnforceTeacherOwnership()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        using (var adminClient = await CreateAdminClientAsync(factory))
        {
            var stuCsvResp = await adminClient.GetAsync("/Students/ExportCsv");
            stuCsvResp.StatusCode.Should().Be(HttpStatusCode.OK);
            stuCsvResp.Content.Headers.ContentType?.MediaType.Should().Be("text/csv");
            var stuCsv = await stuCsvResp.Content.ReadAsStringAsync();
            stuCsv.Should().Contain("StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate");
            stuCsv.Should().Contain("SV2026001");

            var rosterCsvResp = await adminClient.GetAsync("/Courses/ExportRosterCsv/PROG101");
            rosterCsvResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var rosterCsv = await rosterCsvResp.Content.ReadAsStringAsync();
            rosterCsv.Should().Contain("SV2026001");
            rosterCsv.Should().Contain("PROG101");
        }

        // Teacher can export own course roster (PROG101), but receives 403 on other teacher's course (BUS201)
        using var teacherClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });
        await AuthTestHelper.LoginAsAsync(teacherClient, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        (await teacherClient.GetAsync("/Courses/ExportRosterCsv/PROG101")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await teacherClient.GetAsync("/Courses/ExportRosterCsv/BUS201")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Imports_Download10kSample_And_Import10kRows_ShouldPersistAll10000AndShowTelemetry()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = await CreateAdminClientAsync(factory);

        // 1. Download generated 10,000-row sample CSV
        var sampleResp = await client.GetAsync("/Imports/DownloadSampleCsv?rows=10000");
        sampleResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var sampleCsv = await sampleResp.Content.ReadAsStringAsync();
        var lineCount = sampleCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        lineCount.Should().Be(10001);

        // 2. Upload 10,000-row CSV through MVC /Imports/Upload
        var importPageHtml = await client.GetStringAsync("/Imports");
        var token = AuthTestHelper.ExtractAntiForgeryToken(importPageHtml);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(token), "__RequestVerificationToken");
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(sampleCsv));
        bytes.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
        form.Add(bytes, "csvFile", "sample-10k.csv");

        var uploadResp = await client.PostAsync("/Imports/Upload", form);
        uploadResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var resultHtml = await uploadResp.Content.ReadAsStringAsync();
        resultHtml.Should().Contain("10,000");
        resultHtml.Should().Contain("Elapsed time");
        resultHtml.Should().Contain("Peak memory delta");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Students.CountAsync()).Should().Be(10005); // 5 seeded + 10,000 imported
    }

    [Fact]
    public async Task Imports_1000DirtyRows_ShouldIsolateDuplicatesAndMalformedRowsWithoutAborting()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = await CreateAdminClientAsync(factory);

        // Build 1,000-row dirty CSV (mirrors Part 1 TC09):
        // - 980 valid unique rows
        // - 5 duplicate StudentIds (colliding with seeded SV2026001 and earlier CSV rows)
        // - 5 duplicate Emails (colliding with seeded student@sims.local and earlier CSV rows)
        // - 5 malformed rows (missing columns / non-numeric GPA, skipped cleanly in CsvStreamParser)
        // - 5 validator-rejected rows (invalid email format or single-character full name)
        var sb = new StringBuilder();
        sb.AppendLine("StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate");

        for (int i = 1; i <= 980; i++)
        {
            sb.AppendLine($"SV2026{2000 + i:D4},Dirty Bench Student {i:D4},dirty{i}@sims.edu.vn,3.25,DEP-CS,2026-09-01");
        }
        // 5 duplicate StudentIds
        sb.AppendLine("SV2026001,Dup Seed Id,dupid0@sims.edu.vn,3.50,DEP-CS,2026-09-01");
        for (int i = 1; i <= 4; i++)
        {
            sb.AppendLine($"SV2026{2000 + i:D4},Dup Batch Id {i},dupid{i}@sims.edu.vn,3.40,DEP-CS,2026-09-01");
        }
        // 5 duplicate Emails
        sb.AppendLine("SV20268001,Dup Seed Email,student@sims.local,3.50,DEP-CS,2026-09-01");
        for (int i = 1; i <= 4; i++)
        {
            sb.AppendLine($"SV2026800{1 + i},Dup Batch Email {i},dirty{i}@sims.edu.vn,3.40,DEP-BUS,2026-09-01");
        }
        // 5 malformed rows (dropped at parser stage)
        sb.AppendLine("CORRUPT_MISSING_COLUMNS_ONLY_ONE_TOKEN");
        sb.AppendLine("SV20268101,Missing Columns,onlythree@sims.edu.vn");
        sb.AppendLine("SV20268102,Non Numeric Gpa,nan@sims.edu.vn,NOT_A_FLOAT,DEP-CS,2026-09-01");
        sb.AppendLine("SV20268103,Out Of Range Gpa,highgpa@sims.edu.vn,4.90,DEP-CS,2026-09-01");
        sb.AppendLine("SV20268104,Negative Gpa,lowgpa@sims.edu.vn,-1.20,DEP-CS,2026-09-01");
        // 5 validation-error rows (parsed as Student, rejected by StudentDtoValidator: 1-char name / bad email)
        for (int i = 1; i <= 5; i++)
        {
            sb.AppendLine($"SV2026820{i},X,valerr{i}@sims.edu.vn,3.10,DEP-CS,2026-09-01");
        }

        var importPageHtml = await client.GetStringAsync("/Imports");
        var token = AuthTestHelper.ExtractAntiForgeryToken(importPageHtml);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(token), "__RequestVerificationToken");
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(sb.ToString()));
        bytes.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
        form.Add(bytes, "csvFile", "dirty-1k.csv");

        var uploadResp = await client.PostAsync("/Imports/Upload", form);
        uploadResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.Students.CountAsync()).Should().Be(985); // 5 seeded + 980 valid rows imported
    }
}
