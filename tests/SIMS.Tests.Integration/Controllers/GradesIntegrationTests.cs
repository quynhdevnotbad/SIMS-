// SIMS.Tests.Integration/Controllers/GradesIntegrationTests.cs
// Verifies GradeRecords: Teacher ownership, enrolled-only guard, 0-100 validation, GPA recalculation, Student Transcript isolation, and Admin CSV export.

using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class GradesIntegrationTests
{
    private static HttpClient CreateClient(SimsWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });

    [Fact]
    public async Task Teacher_CanGradeOwnEnrolledStudent_AndRecalculatesStudentGpa()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var rosterHtml = await client.GetStringAsync("/Courses/Roster/PROG101");
        var token = AuthTestHelper.ExtractAntiForgeryToken(rosterHtml);

        var postResp = await client.PostAsync("/Grades/Record", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["StudentId"] = "SV2026001",
            ["CourseCode"] = "PROG101",
            ["Semester"] = "2026-S1",
            ["NumericScore"] = "86.5",
            ["Remarks"] = "Updated midterm + final"
        }));

        postResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedHtml = await postResp.Content.ReadAsStringAsync();
        updatedHtml.Should().Contain("86.5");
        updatedHtml.Should().Contain("A-");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        var grade = await db.GradeRecords.FirstAsync(g => g.StudentId == "SV2026001" && g.CourseCode == "PROG101");
        grade.LetterGrade.Should().Be("A-");
        grade.GradePoints.Should().Be(3.7);
        var student = await db.Students.FirstAsync(s => s.StudentId == "SV2026001");
        student.Gpa.Should().Be(3.7);
    }

    [Fact]
    public async Task Teacher_CannotGradeOtherTeachersCourse_ShouldReturn403Forbidden()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var rosterHtml = await client.GetStringAsync("/Courses/Roster/PROG101");
        var token = AuthTestHelper.ExtractAntiForgeryToken(rosterHtml);

        // BUS201 belongs to TCH-002, not TCH-001
        var resp = await client.PostAsync("/Grades/Record", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["StudentId"] = "SV2026003",
            ["CourseCode"] = "BUS201",
            ["Semester"] = "2026-S1",
            ["NumericScore"] = "95"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("-5")]
    [InlineData("105")]
    public async Task Teacher_ScoreOutside0To100_ShouldBeRejected(string invalidScore)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var rosterHtml = await client.GetStringAsync("/Courses/Roster/PROG101");
        var token = AuthTestHelper.ExtractAntiForgeryToken(rosterHtml);

        var resp = await client.PostAsync("/Grades/Record", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["StudentId"] = "SV2026001",
            ["CourseCode"] = "PROG101",
            ["Semester"] = "2026-S2",
            ["NumericScore"] = invalidScore
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resp.Content.ReadAsStringAsync()).Should().Contain("between 0 and 100");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        (await db.GradeRecords.AnyAsync(g => g.StudentId == "SV2026001" && g.Semester == "2026-S2")).Should().BeFalse();
    }

    [Fact]
    public async Task Teacher_CannotGradeUnenrolledStudent_ShouldBeRejected()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);

        var rosterHtml = await client.GetStringAsync("/Courses/Roster/PROG101");
        var token = AuthTestHelper.ExtractAntiForgeryToken(rosterHtml);

        // SV2026005 is not enrolled in PROG101
        var resp = await client.PostAsync("/Grades/Record", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["StudentId"] = "SV2026005",
            ["CourseCode"] = "PROG101",
            ["Semester"] = "2026-S1",
            ["NumericScore"] = "80"
        }));

        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resp.Content.ReadAsStringAsync()).Should().Contain("not enrolled");
    }

    [Fact]
    public async Task Student_CanViewOwnTranscript_CannotViewOtherStudentTranscript()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var ownResp = await client.GetAsync("/Grades/Transcript");
        ownResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ownResp.Content.ReadAsStringAsync();
        html.Should().Contain("SV2026001");
        html.Should().Contain("PROG101");
        html.Should().Contain("92.0");

        // Another student's transcript -> 403 Forbidden
        var otherResp = await client.GetAsync("/Grades/Transcript/SV2026003");
        otherResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin Grades overview -> 403 Forbidden
        (await client.GetAsync("/Grades")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_CanViewAllGradesAndExportCsv()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(client, SimsDbInitializer.DemoAdminEmail, SimsDbInitializer.DemoAdminPassword);

        var pageResp = await client.GetAsync("/Grades");
        pageResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await pageResp.Content.ReadAsStringAsync();
        html.Should().Contain("SV2026001");
        html.Should().Contain("SV2026003");

        var csvResp = await client.GetAsync("/Grades/ExportCsv");
        csvResp.StatusCode.Should().Be(HttpStatusCode.OK);
        csvResp.Content.Headers.ContentType?.MediaType.Should().Be("text/csv");
        var csv = await csvResp.Content.ReadAsStringAsync();
        csv.Should().Contain("StudentId,StudentName,CourseCode");
        csv.Should().Contain("SV2026001");
        csv.Should().Contain("PROG101");
    }

    [Fact]
    public async Task SeededStudent_SV2026001_GpaIsConsistentAcrossDashboardRosterEnrollmentsAndTranscript()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
            var sv1 = await db.Students.AsNoTracking().FirstAsync(s => s.StudentId == "SV2026001");
            var sv3 = await db.Students.AsNoTracking().FirstAsync(s => s.StudentId == "SV2026003");
            sv1.Gpa.Should().Be(4.00);
            sv3.Gpa.Should().Be(3.30);
        }

        using var studentClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(studentClient, SimsDbInitializer.DemoStudentEmail, SimsDbInitializer.DemoStudentPassword);

        var dashHtml = await studentClient.GetStringAsync("/Dashboard");
        var transcriptHtml = await studentClient.GetStringAsync("/Grades/Transcript");
        var enrollmentsHtml = await studentClient.GetStringAsync("/Enrollments");

        dashHtml.Should().Contain("4.00");
        dashHtml.Should().NotContain("3.85");
        transcriptHtml.Should().Contain("4.00");
        enrollmentsHtml.Should().Contain("4.00");
        enrollmentsHtml.Should().NotContain("3.85");

        using var teacherClient = CreateClient(factory);
        await AuthTestHelper.LoginAsAsync(teacherClient, SimsDbInitializer.DemoTeacherEmail, SimsDbInitializer.DemoTeacherPassword);
        var rosterHtml = await teacherClient.GetStringAsync("/Courses/Roster/PROG101");
        rosterHtml.Should().Contain("4.00");
        rosterHtml.Should().NotContain("3.85");
    }
}
