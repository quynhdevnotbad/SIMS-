// SIMS.Tests.Unit/Domain/StudentTests.cs
using FluentAssertions;
using SIMS.Domain.Entities;
using Xunit;

namespace SIMS.Tests.Unit.Domain;

public class StudentTests
{
    [Fact]
    public void CreateStudent_WithValidParameters_InitializesCorrectly()
    {
        // Arrange & Act
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);

        // Assert
        student.StudentId.Should().Be("SV2026001");
        student.FullName.Should().Be("Lê Mạnh Quỳnh");
        student.Email.Should().Be("quynh@btec.edu.vn");
        student.Gpa.Should().Be(3.85);
        student.DepartmentId.Should().Be("DEP_COMPUTING");
        student.GetRole().Should().Be("Student");
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(4.1)]
    [InlineData(5.0)]
    public void CreateStudent_WithInvalidGpa_ThrowsArgumentOutOfRangeException(double invalidGpa)
    {
        // Act
        Action act = () => new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", invalidGpa, "DEP_COMPUTING", DateTime.UtcNow);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
           .WithParameterName("gpa");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void CreateStudent_WithEmptyId_ThrowsArgumentException(string? invalidId)
    {
        // Act
        Action act = () => new Student(invalidId!, "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", DateTime.UtcNow);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("invalid-email")]
    [InlineData("no-at-sign.com")]
    public void CreateStudent_WithMalformedEmail_ThrowsArgumentException(string invalidEmail)
    {
        // Act
        Action act = () => new Student("SV2026001", "Lê Mạnh Quỳnh", invalidEmail, 3.5, "DEP_COMPUTING", DateTime.UtcNow);

        // Assert
        act.Should().Throw<ArgumentException>()
           .WithParameterName("Email");
    }

    [Fact]
    public void UpdateGpa_WithValidGpa_UpdatesSuccessfully()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.0, "DEP_COMPUTING", DateTime.UtcNow);

        // Act
        student.UpdateGpa(3.95);

        // Assert
        student.Gpa.Should().Be(3.95);
    }

    [Fact]
    public void AddAcademicRecord_DemonstratesCompositionOwnership()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", DateTime.UtcNow);
        var record = new AcademicRecord("PROG101", 3.8, 4, "Fall 2026");

        // Act
        student.AddAcademicRecord(record);

        // Assert
        student.AcademicRecords.Should().HaveCount(1);
        student.AcademicRecords.First().CourseCode.Should().Be("PROG101");
        student.AcademicRecords.First().Grade.Should().Be(3.8);
    }
}
