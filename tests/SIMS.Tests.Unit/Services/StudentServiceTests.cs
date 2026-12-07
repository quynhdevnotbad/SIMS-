// SIMS.Tests.Unit/Services/StudentServiceTests.cs
// Demonstrates Unit Testing with Moq test doubles and FluentAssertions.

using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SIMS.Application.DTOs;
using SIMS.Application.Services;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using Xunit;

namespace SIMS.Tests.Unit.Services;

public class StudentServiceTests
{
    private readonly Mock<IStudentReader> _mockReader;
    private readonly Mock<IStudentWriter> _mockWriter;
    private readonly Mock<IValidator<StudentDto>> _mockValidator;
    private readonly Mock<ILogger<StudentService>> _mockLogger;
    private readonly StudentService _sut; // System Under Test

    public StudentServiceTests()
    {
        _mockReader = new Mock<IStudentReader>();
        _mockWriter = new Mock<IStudentWriter>();
        _mockValidator = new Mock<IValidator<StudentDto>>();
        _mockLogger = new Mock<ILogger<StudentService>>();

        _sut = new StudentService(_mockReader.Object, _mockWriter.Object, _mockValidator.Object, _mockLogger.Object);
    }

    [Fact]
    public async Task RegisterStudent_WithValidData_ReturnsSuccessAndPersists()
    {
        // Arrange
        var dto = new StudentDto
        {
            StudentId = "SV2026001",
            FullName = "Lê Mạnh Quỳnh",
            Email = "quynh@btec.edu.vn",
            Gpa = 3.85,
            DepartmentId = "DEP_COMPUTING"
        };

        _mockValidator.Setup(v => v.ValidateAsync(dto)).ReturnsAsync(ValidationResult.Valid());
        _mockReader.Setup(r => r.GetByIdAsync(dto.StudentId)).ReturnsAsync((Student?)null);
        _mockWriter.Setup(w => w.AddAsync(It.IsAny<Student>())).ReturnsAsync(true);

        // Act
        var result = await _sut.RegisterStudentAsync(dto);

        // Assert
        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.StudentId.Should().Be("SV2026001");
        result.Data.FullName.Should().Be("Lê Mạnh Quỳnh");

        _mockWriter.Verify(w => w.AddAsync(It.Is<Student>(s => s.StudentId == "SV2026001")), Times.Once);
    }

    [Fact]
    public async Task RegisterStudent_WithValidationFailure_ReturnsErrorsAndNeverPersists()
    {
        // Arrange
        var dto = new StudentDto { StudentId = "" };
        var validation = ValidationResult.Invalid("Student ID is required.");
        _mockValidator.Setup(v => v.ValidateAsync(dto)).ReturnsAsync(validation);

        // Act
        var result = await _sut.RegisterStudentAsync(dto);

        // Assert
        result.Success.Should().BeFalse();
        result.Errors.Should().Contain("Student ID is required.");
        _mockWriter.Verify(w => w.AddAsync(It.IsAny<Student>()), Times.Never);
    }

    [Fact]
    public async Task RegisterStudent_WhenStudentAlreadyExists_ReturnsFail()
    {
        // Arrange
        var dto = new StudentDto
        {
            StudentId = "SV2026001",
            FullName = "Lê Mạnh Quỳnh",
            Email = "quynh@btec.edu.vn",
            Gpa = 3.85,
            DepartmentId = "DEP_COMPUTING"
        };
        var existingStudent = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);

        _mockValidator.Setup(v => v.ValidateAsync(dto)).ReturnsAsync(ValidationResult.Valid());
        _mockReader.Setup(r => r.GetByIdAsync(dto.StudentId)).ReturnsAsync(existingStudent);

        // Act
        var result = await _sut.RegisterStudentAsync(dto);

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("already exists");
        _mockWriter.Verify(w => w.AddAsync(It.IsAny<Student>()), Times.Never);
    }

    [Fact]
    public async Task GetStudentById_WhenExists_ReturnsStudent()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);
        _mockReader.Setup(r => r.GetByIdAsync("SV2026001")).ReturnsAsync(student);

        // Act
        var result = await _sut.GetStudentByIdAsync("SV2026001");

        // Assert
        result.Success.Should().BeTrue();
        result.Data.Should().BeSameAs(student);
    }

    [Fact]
    public async Task GetStudentById_WhenMissing_ReturnsNotFoundFail()
    {
        // Arrange
        _mockReader.Setup(r => r.GetByIdAsync("UNKNOWN")).ReturnsAsync((Student?)null);

        // Act
        var result = await _sut.GetStudentByIdAsync("UNKNOWN");

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("not found");
    }
}
