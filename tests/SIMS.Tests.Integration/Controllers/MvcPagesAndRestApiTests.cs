// SIMS.Tests.Integration/Controllers/MvcPagesAndRestApiTests.cs
// Verifies authenticated Admin MVC views return HTTP 200 and REST API endpoints return exact status codes.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using SIMS.Application.DTOs;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Controllers;

public class MvcPagesAndRestApiTests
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

    [Theory]
    [InlineData("/")]
    [InlineData("/Dashboard")]
    [InlineData("/Students")]
    [InlineData("/Students/Create")]
    [InlineData("/Courses")]
    [InlineData("/Courses/Create")]
    [InlineData("/Teachers")]
    [InlineData("/Users")]
    [InlineData("/Enrollments")]
    [InlineData("/Imports")]
    [InlineData("/AuditLog")]
    [InlineData("/Benchmark")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task MvcPages_And_Swagger_ShouldReturnHttp200_ForAuthenticatedAdmin(string url)
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = await CreateAdminClientAsync(factory);

        var response = await client.GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RestApi_StudentsCrud_ShouldReturnExpectedStatusCodes()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = await CreateAdminClientAsync(factory);

        // GET all seeded students
        var listResp = await client.GetAsync("/api/students");
        listResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // POST create new student -> 201 Created
        var dto = new StudentDto
        {
            StudentId = "SV2026901",
            FullName = "Integration Test Student",
            Email = "itest@btec.edu.vn",
            Gpa = 3.55,
            DepartmentId = "DEP-CS"
        };
        var createResp = await client.PostAsJsonAsync("/api/students", dto);
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        // POST duplicate -> 400 BadRequest
        var dupResp = await client.PostAsJsonAsync("/api/students", dto);
        dupResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // GET by ID -> 200 OK
        var getResp = await client.GetAsync("/api/students/SV2026901");
        getResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // DELETE -> 204 NoContent
        var delResp = await client.DeleteAsync("/api/students/SV2026901");
        delResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // GET deleted -> 404 NotFound
        var missingResp = await client.GetAsync("/api/students/SV2026901");
        missingResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RestApi_Imports_And_AuditLogs_And_Benchmark_ShouldReturnValidResponses()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var client = await CreateAdminClientAsync(factory);

        // 1. Audit Logs endpoint -> 200 OK with seeded record
        var auditResp = await client.GetAsync("/api/audit-logs");
        auditResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var auditJson = await auditResp.Content.ReadAsStringAsync();
        auditJson.Should().Contain("SV2026001");

        // 2. Benchmark endpoint -> 200 OK for existing student, 404 for unknown
        var benchOk = await client.GetAsync("/api/benchmark/cache?studentId=SV2026001&iterations=20");
        benchOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var benchMissing = await client.GetAsync("/api/benchmark/cache?studentId=UNKNOWN999&iterations=20");
        benchMissing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 3. Import CSV REST endpoint -> 400 on empty, 200 on valid multipart CSV
        using var emptyContent = new MultipartFormDataContent();
        var badImport = await client.PostAsync("/api/imports/students", emptyContent);
        badImport.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var csv = "StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate\n" +
                  "SV2026910,Alice Nguyen,alice9100@btec.edu.vn,3.70,DEP-CS,2026-09-01\n" +
                  "SV2026911,Bob Tran,bob9101@btec.edu.vn,3.10,DEP-BUS,2026-09-01\n" +
                  "SV2026910,Alice Dup,alice9100@btec.edu.vn,3.70,DEP-CS,2026-09-01\n";

        using var form = new MultipartFormDataContent();
        var fileBytes = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        fileBytes.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
        form.Add(fileBytes, "file", "test_upload.csv");

        var importResp = await client.PostAsync("/api/imports/students", form);
        importResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = await importResp.Content.ReadFromJsonAsync<CsvImportSummaryDto>();
        summary.Should().NotBeNull();
        summary!.TotalRead.Should().Be(3);
        summary.ImportedCount.Should().Be(2);
        summary.DuplicateCount.Should().Be(1);
    }
}
