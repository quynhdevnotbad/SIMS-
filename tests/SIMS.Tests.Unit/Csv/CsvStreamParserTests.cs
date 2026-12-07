// SIMS.Tests.Unit/Csv/CsvStreamParserTests.cs
// Verifies O(1) streaming CSV parser: valid multi-row streaming, empty/header-only streams,
// malformed/corrupt row isolation, UTF-8 Vietnamese diacritics preservation, and error resilience.

using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Csv;
using Xunit;

namespace SIMS.Tests.Unit.Csv;

public class CsvStreamParserTests
{
    private readonly CsvStreamParser _parser = new(NullLogger<CsvStreamParser>.Instance);

    private static async Task<List<Student>> ReadAllAsync(ICollection<Student>? _ = null, string csv = "")
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var parser = new CsvStreamParser(NullLogger<CsvStreamParser>.Instance);
        var results = new List<Student>();
        await foreach (var s in parser.StreamStudentsAsync(stream))
        {
            results.Add(s);
        }
        return results;
    }

    [Fact]
    public async Task StreamStudentsAsync_WithValidMultiRowCsv_StreamsAllStudentsAccurately()
    {
        // Arrange
        var csv = """
            StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate
            SV2026001,Nguyen Minh Khoi,student@sims.local,4.00,DEP-CS,2026-09-01T00:00:00Z
            SV2026002,Nguyen Van An,an.nv@sims.local,3.45,DEP-CS,2026-09-02T00:00:00Z
            SV2026003,Tran Thi Mai,mai.tt@sims.local,3.30,DEP-BUS,2026-09-03T00:00:00Z
            """;

        // Act
        var students = await ReadAllAsync(csv: csv);

        // Assert
        students.Should().HaveCount(3);
        students[0].StudentId.Should().Be("SV2026001");
        students[0].Gpa.Should().Be(4.00);
        students[0].DepartmentId.Should().Be("DEP-CS");
        students[2].StudentId.Should().Be("SV2026003");
        students[2].DepartmentId.Should().Be("DEP-BUS");
    }

    [Fact]
    public async Task StreamStudentsAsync_WithEmptyStream_YieldsZeroStudentsWithoutThrowing()
    {
        // Arrange
        using var stream = new MemoryStream(Array.Empty<byte>());

        // Act
        var students = new List<Student>();
        await foreach (var s in _parser.StreamStudentsAsync(stream))
        {
            students.Add(s);
        }

        // Assert
        students.Should().BeEmpty();
    }

    [Fact]
    public async Task StreamStudentsAsync_WithHeaderOnlyAndBlankLines_YieldsZeroStudents()
    {
        // Arrange
        var csv = "StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate\n   \n\t\n";

        // Act
        var students = await ReadAllAsync(csv: csv);

        // Assert
        students.Should().BeEmpty();
    }

    [Fact]
    public async Task StreamStudentsAsync_WithMalformedAndMissingColumnRows_IsolatesErrorsWithoutAborting()
    {
        // Arrange
        var csv = """
            StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate
            SV2026001,Nguyễn Minh Khôi,student@sims.local,4.00,DEP-CS,2026-09-01T00:00:00Z
            INVALID_ROW_MISSING_COLUMNS
            SV2026099,Broken Gpa,broken@sims.edu.vn,NOT_A_NUMBER,DEP-CS,2026-09-01T00:00:00Z
            SV2026002,Nguyễn Văn An,an.nv@sims.local,3.45,DEP-CS,2026-09-01T00:00:00Z
            """;

        // Act
        var students = await ReadAllAsync(csv: csv);

        // Assert
        students.Should().HaveCount(2);
        students[0].StudentId.Should().Be("SV2026001");
        students[1].StudentId.Should().Be("SV2026002");
    }

    [Fact]
    public async Task StreamStudentsAsync_PreservesUtf8VietnameseDiacriticsExactly()
    {
        // Arrange
        var csv = """
            StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate
            SV2026010,Đỗ Gia Huy,huy.dg@sims.edu.vn,3.65,DEP-CS,2026-09-01
            SV2026011,Vũ Minh Đức,duc.vm@sims.edu.vn,2.80,DEP-DES,2026-09-01
            SV2026012,Trần Thị Phương Thảo,thao.ttp@sims.edu.vn,3.90,DEP-BUS,2026-09-01
            """;

        // Act
        var students = await ReadAllAsync(csv: csv);

        // Assert
        students.Should().HaveCount(3);
        students[0].FullName.Should().Be("Đỗ Gia Huy");
        students[1].FullName.Should().Be("Vũ Minh Đức");
        students[2].FullName.Should().Be("Trần Thị Phương Thảo");
    }

    [Fact]
    public async Task StreamStudentsAsync_WithMixedValidBlankAndDomainInvalidRows_KeepsOnlyValidStudents()
    {
        // Arrange (row 2 has GPA 4.75 violating Student domain invariant; row 3 has missing email; row 4 omits optional date)
        var csv = """
            StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate
            SV2026020,Phạm Hoàng Long,long.ph@sims.edu.vn,3.60,DEP-CS,2026-09-01

            SV2026021,Invalid Gpa Student,badgpa@sims.edu.vn,4.75,DEP-CS,2026-09-01
            SV2026022,Missing Email,,3.10,DEP-CS,2026-09-01
            SV2026023,Ngô Khánh Linh,linh.nk@sims.edu.vn,3.50,DEP-BUS
            """;

        // Act
        var students = await ReadAllAsync(csv: csv);

        // Assert
        students.Should().HaveCount(2);
        students.Select(s => s.StudentId).Should().ContainInOrder("SV2026020", "SV2026023");
    }
}
