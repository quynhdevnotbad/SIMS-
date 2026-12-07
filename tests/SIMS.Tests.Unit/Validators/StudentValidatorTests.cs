// SIMS.Tests.Unit/Validators/StudentValidatorTests.cs
using FluentAssertions;
using SIMS.Application.DTOs;
using SIMS.Application.Validators;
using Xunit;

namespace SIMS.Tests.Unit.Validators;

public class StudentValidatorTests
{
    private readonly StudentDtoValidator _validator = new();

    [Fact]
    public void Validate_ValidDto_ReturnsValid()
    {
        var dto = new StudentDto
        {
            StudentId = "SV2026001",
            FullName = "Lê Mạnh Quỳnh",
            Email = "quynh@btec.edu.vn",
            Gpa = 3.85,
            DepartmentId = "DEP_COMPUTING"
        };

        var result = _validator.Validate(dto);

        result.IsValid.Should().BeTrue();
        result.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", "Student ID is required.")]
    [InlineData("SV2026001", "A", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", "Full name must be at least 2 characters.")]
    [InlineData("SV2026001", "Lê Mạnh Quỳnh", "invalidemail", 3.5, "DEP_COMPUTING", "Email address format is invalid.")]
    [InlineData("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 4.5, "DEP_COMPUTING", "GPA must be between 0.0 and 4.0.")]
    public void Validate_InvalidDto_ReturnsSpecificErrors(string id, string name, string email, double gpa, string dept, string expectedError)
    {
        var dto = new StudentDto
        {
            StudentId = id,
            FullName = name,
            Email = email,
            Gpa = gpa,
            DepartmentId = dept
        };

        var result = _validator.Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(expectedError);
    }
}
