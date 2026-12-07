// SIMS.Tests.Unit/Patterns/PersonFactoryTests.cs
using FluentAssertions;
using SIMS.Application.DTOs;
using SIMS.Application.Factories;
using SIMS.Domain.Entities;
using Xunit;

namespace SIMS.Tests.Unit.Patterns;

public class PersonFactoryTests
{
    private readonly PersonFactory _factory = new();

    [Fact]
    public void CreatePerson_StudentRole_ReturnsStudentInstance()
    {
        var dto = new PersonDto
        {
            Code = "SV2026001",
            FullName = "Lê Mạnh Quỳnh",
            Email = "quynh@btec.edu.vn",
            DepartmentId = "DEP_COMPUTING",
            Gpa = 3.8
        };

        var person = _factory.CreatePerson("STUDENT", dto);

        person.Should().BeOfType<Student>();
        person.GetRole().Should().Be("Student");
        person.Id.Should().Be("SV2026001");
        ((Student)person).Gpa.Should().Be(3.8);
    }

    [Fact]
    public void CreatePerson_FacultyRole_ReturnsFacultyInstance()
    {
        var dto = new PersonDto
        {
            Code = "GV001",
            FullName = "Đinh Văn Đông",
            Email = "dongdv@btec.edu.vn",
            DepartmentId = "DEP_COMPUTING"
        };

        var person = _factory.CreatePerson("FACULTY", dto);

        person.Should().BeOfType<Faculty>();
        person.GetRole().Should().Be("Faculty");
        person.FullName.Should().Be("Đinh Văn Đông");
    }

    [Fact]
    public void CreatePerson_AdminRole_ReturnsAdministratorInstance()
    {
        var dto = new PersonDto
        {
            Code = "ADM001",
            FullName = "Quản Trị Viên",
            Email = "admin@btec.edu.vn",
            DepartmentId = "DEP_ADMIN"
        };

        var person = _factory.CreatePerson("ADMIN", dto);

        person.Should().BeOfType<Administrator>();
        person.GetRole().Should().Be("Administrator");
    }

    [Fact]
    public void CreatePerson_UnsupportedRole_ThrowsArgumentException()
    {
        var dto = new PersonDto { Code = "X01", FullName = "Unknown", Email = "x@btec.edu.vn" };
        Action act = () => _factory.CreatePerson("INVALID_ROLE", dto);
        act.Should().Throw<ArgumentException>().WithMessage("*Unsupported user role*");
    }
}
