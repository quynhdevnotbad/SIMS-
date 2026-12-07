// SIMS.Tests.Integration/Persistence/DatabaseWorkflowIntegrationTests.cs
// End-to-end integration tests over EF Core SQLite In-Memory covering:
// Student CRUD, Course CRUD, Strategy Enrollment Rules (GPA / Department / Capacity),
// Observer Audit Log persistence, CachingStudentRepository Decorator, and Batched CSV Import.

using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Tests.Integration.Fixtures;

namespace SIMS.Tests.Integration.Persistence;

public class DatabaseWorkflowIntegrationTests
{
    [Fact]
    public async Task StudentCrud_ShouldPersistUpdateAndDeleteInSqliteDatabase()
    {
        using var factory = new SimsWebApplicationFactory(seedData: false);
        using var scope = factory.Services.CreateScope();
        var studentService = scope.ServiceProvider.GetRequiredService<IStudentService>();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        // Create
        var createRes = await studentService.RegisterStudentAsync(new StudentDto
        {
            StudentId = "SV2026801",
            FullName = "Nguyen Van Mot",
            Email = "mot@btec.edu.vn",
            Gpa = 3.20,
            DepartmentId = "DEP-CS"
        });
        createRes.Success.Should().BeTrue();

        // Update profile & GPA
        var updProfile = await studentService.UpdateStudentProfileAsync("SV2026801", "Nguyen Van Mot Updated", "mot.updated@btec.edu.vn");
        updProfile.Success.Should().BeTrue();
        var updGpa = await studentService.UpdateStudentGpaAsync("SV2026801", 3.90);
        updGpa.Success.Should().BeTrue();

        // Read back through IStudentService (cache invalidated on write)
        var fetched = await studentService.GetStudentByIdAsync("SV2026801");
        fetched.Success.Should().BeTrue();
        fetched.Data!.FullName.Should().Be("Nguyen Van Mot Updated");
        fetched.Data.Gpa.Should().Be(3.90);

        // Delete
        var delRes = await studentService.DeleteStudentAsync("SV2026801");
        delRes.Success.Should().BeTrue();
        (await db.Students.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CourseCrud_ShouldPersistAndUpdateInSqliteDatabase()
    {
        using var factory = new SimsWebApplicationFactory(seedData: false);
        using var scope = factory.Services.CreateScope();
        var courseService = scope.ServiceProvider.GetRequiredService<ICourseService>();
        var courseRepo = scope.ServiceProvider.GetRequiredService<ICourseRepository>();

        var created = await courseService.CreateCourseAsync(new CourseDto
        {
            CourseCode = "COMP500",
            Title = "Distributed Systems",
            Credits = 4,
            DepartmentId = "DEP-CS",
            MaxCapacity = 20
        });
        created.Success.Should().BeTrue();

        var loaded = await courseService.GetCourseByCodeAsync("COMP500");
        loaded.Success.Should().BeTrue();
        loaded.Data!.Title.Should().Be("Distributed Systems");

        var edited = new Course("COMP500", "Distributed Systems Advanced", 4, "DEP-CS", 35);
        (await courseRepo.UpdateAsync(edited)).Should().BeTrue();

        var reloaded = await courseService.GetCourseByCodeAsync("COMP500");
        reloaded.Data!.MaxCapacity.Should().Be(35);
        reloaded.Data.Title.Should().Be("Distributed Systems Advanced");
    }

    [Fact]
    public async Task Enrollment_StrategyRules_ShouldPassValid_AndRejectGpaDepartmentAndCapacity()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var scope = factory.Services.CreateScope();
        var enrollmentService = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        // 1. Fail GPA rule: SV2026005 has GPA 1.65 < 2.0
        var gpaFail = await enrollmentService.EnrollStudentInCourseAsync("SV2026005", "PROG101");
        gpaFail.Success.Should().BeFalse();
        gpaFail.ErrorMessage.Should().Contain("GPA");

        // 2. Fail Department rule: SV2026003 is DEP-BUS, PROG101 is DEP-CS
        var deptFail = await enrollmentService.EnrollStudentInCourseAsync("SV2026003", "PROG101");
        deptFail.Success.Should().BeFalse();
        deptFail.ErrorMessage.Should().Contain("Department");

        // 3. Pass all 3 rules: SV2026002 (DEP-CS, GPA 3.45) -> PROG101 (capacity 1/2 -> becomes 2/2)
        var passRes = await enrollmentService.EnrollStudentInCourseAsync("SV2026002", "PROG101");
        passRes.Success.Should().BeTrue();

        // 4. Fail Capacity rule: PROG101 is now full (2/2), so SV2026004 (DEP-CS, GPA 3.60) is rejected
        var capFail = await enrollmentService.EnrollStudentInCourseAsync("SV2026004", "PROG101");
        capFail.Success.Should().BeFalse();
        capFail.ErrorMessage.Should().Contain("capacity");

        // 5. Verify Observer Subscriber asynchronously persisted AuditLog to DB
        var deadline = DateTime.UtcNow.AddSeconds(3);
        bool auditFound = false;
        while (DateTime.UtcNow < deadline)
        {
            auditFound = await db.AuditLogs.AsNoTracking()
                .AnyAsync(a => a.StudentId == "SV2026002" && a.CourseCode == "PROG101");
            if (auditFound) break;
            await Task.Delay(50);
        }
        auditFound.Should().BeTrue("Observer DbAuditLogSubscriber should persist enrollment event");
    }

    [Fact]
    public async Task BatchCsvImport_ShouldStreamOver1000RowsIntoDatabaseInBatchesAndSkipDuplicates()
    {
        using var factory = new SimsWebApplicationFactory(seedData: false);
        using var scope = factory.Services.CreateScope();
        var importService = scope.ServiceProvider.GetRequiredService<ICsvImportService>();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();

        // Generate 1,250 unique students + 5 duplicate rows to cross the 1,000-row batch boundary
        var sb = new StringBuilder();
        sb.AppendLine("StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate");
        for (int i = 1; i <= 1250; i++)
        {
            sb.AppendLine($"BH{i:D5},Student {i},student{i}@btec.edu.vn,3.40,DEP-CS,2026-09-01");
        }
        for (int i = 1; i <= 5; i++)
        {
            sb.AppendLine($"BH{i:D5},Duplicate {i},student{i}@btec.edu.vn,3.40,DEP-CS,2026-09-01");
        }

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString()));
        var summary = await importService.ImportStudentsFromCsvAsync(stream);

        summary.TotalRead.Should().Be(1255);
        summary.ImportedCount.Should().Be(1250);
        summary.DuplicateCount.Should().Be(5);
        summary.CorruptCount.Should().Be(0);
        (await db.Students.CountAsync()).Should().Be(1250);
    }

    [Fact]
    public async Task CachingDecorator_ShouldServeCachedStudentAfterFirstEfRead()
    {
        using var factory = new SimsWebApplicationFactory(seedData: true);
        using var scope = factory.Services.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IStudentReader>();
        var cache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();

        var cacheKey = "student_cache_SV2026001";
        cache.Remove(cacheKey);
        cache.TryGetValue(cacheKey, out Student? before).Should().BeFalse();

        // First call populates IMemoryCache via CachingStudentRepository wrapping EfStudentRepository
        var first = await reader.GetByIdAsync("SV2026001");
        first.Should().NotBeNull();
        cache.TryGetValue(cacheKey, out Student? cached).Should().BeTrue();
        cached!.StudentId.Should().Be("SV2026001");

        // Second call returns cached object
        var second = await reader.GetByIdAsync("SV2026001");
        second.Should().BeSameAs(cached);
    }
}
