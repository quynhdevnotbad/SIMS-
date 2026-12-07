// SIMS.Tests.Unit/Domain/CourseTests.cs
using FluentAssertions;
using SIMS.Domain.Entities;
using Xunit;

namespace SIMS.Tests.Unit.Domain;

public class CourseTests
{
    [Fact]
    public void CreateCourse_ValidParameters_InitializesCorrectly()
    {
        // Act
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        // Assert
        course.CourseCode.Should().Be("PROG101");
        course.Title.Should().Be("Applied Programming");
        course.Credits.Should().Be(4);
        course.MaxCapacity.Should().Be(30);
        course.CurrentEnrollment.Should().Be(0);
        course.HasCapacity.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void CreateCourse_InvalidCapacity_ThrowsArgumentOutOfRangeException(int invalidCap)
    {
        Action act = () => new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", invalidCap);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("maxCapacity");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(15)]
    public void CreateCourse_InvalidCredits_ThrowsArgumentOutOfRangeException(int invalidCredits)
    {
        Action act = () => new Course("PROG101", "Applied Programming", invalidCredits, "DEP_COMPUTING", 30);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("credits");
    }

    [Fact]
    public void IncrementEnrollment_WhenFull_ThrowsInvalidOperationException()
    {
        // Arrange
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 1);
        course.IncrementEnrollment(); // Current = 1/1

        // Act & Assert
        Action act = () => course.IncrementEnrollment();
        act.Should().Throw<InvalidOperationException>().WithMessage("*full capacity*");
    }
}
