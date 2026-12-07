// SIMS.Tests.Unit/Patterns/LegacyCsvAdapterTests.cs
// Verifies GoF Adapter Pattern (LegacyCsvStudentAdapter) translating legacy semicolon-delimited CSV streams
// into modern Student domain entities via ICsvStreamParser without altering core pipelines.

using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Csv;
using Xunit;

namespace SIMS.Tests.Unit.Patterns;

public class LegacyCsvAdapterTests
{
    private readonly LegacyCsvStudentAdapter _adapter = new(NullLogger<LegacyCsvStudentAdapter>.Instance);

    [Fact]
    public async Task StreamStudentsAsync_WithSemicolonDelimitedRows_AdaptsIntoDomainStudents()
    {
        // Arrange
        var legacyCsv = """
            ID;FullName;Email;GPA;Department
            SV2026101;Nguyễn Minh Khôi;khoi.legacy@sims.edu.vn;3.90;DEP-CS
            SV2026102;Trần Thị Mai;mai.legacy@sims.edu.vn;3.30;DEP-BUS
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(legacyCsv));

        // Act
        var students = new List<Student>();
        await foreach (var s in _adapter.StreamStudentsAsync(stream))
        {
            students.Add(s);
        }

        // Assert
        students.Should().HaveCount(2);
        students[0].StudentId.Should().Be("SV2026101");
        students[0].FullName.Should().Be("Nguyễn Minh Khôi");
        students[0].Gpa.Should().Be(3.90);
        students[1].DepartmentId.Should().Be("DEP-BUS");
    }

    [Fact]
    public async Task StreamStudentsAsync_WithMalformedLegacyRow_SkipsCorruptRowAndContinuesStreaming()
    {
        // Arrange
        var legacyCsv = """
            ID;FullName;Email;GPA;Department
            SV2026103;Phạm Hoàng Long;long.legacy@sims.edu.vn;3.60;DEP-CS
            CORRUPT_ROW_NO_SEMICOLONS
            SV2026104;Invalid Gpa;bad@sims.edu.vn;9.99;DEP-CS
            SV2026105;Vũ Minh Đức;duc.legacy@sims.edu.vn;2.50;DEP-DES
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(legacyCsv));

        // Act
        var students = new List<Student>();
        await foreach (var s in _adapter.StreamStudentsAsync(stream))
        {
            students.Add(s);
        }

        // Assert
        students.Should().HaveCount(2);
        students.Select(s => s.StudentId).Should().ContainInOrder("SV2026103", "SV2026105");
    }

    [Fact]
    public async Task StreamStudentsAsync_WithEmptyLegacyStream_ReturnsEmptySequence()
    {
        // Arrange
        using var stream = new MemoryStream(Array.Empty<byte>());

        // Act
        var students = new List<Student>();
        await foreach (var s in _adapter.StreamStudentsAsync(stream))
        {
            students.Add(s);
        }

        // Assert
        students.Should().BeEmpty();
    }
}
