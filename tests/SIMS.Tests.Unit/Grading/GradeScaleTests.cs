// SIMS.Tests.Unit/Grading/GradeScaleTests.cs
using FluentAssertions;
using SIMS.Infrastructure.Grading;

namespace SIMS.Tests.Unit.Grading;

public class GradeScaleTests
{
    [Theory]
    [InlineData(100.0, "A", 4.0)]
    [InlineData(90.0, "A", 4.0)]
    [InlineData(89.9, "A-", 3.7)]
    [InlineData(85.0, "A-", 3.7)]
    [InlineData(80.0, "B+", 3.3)]
    [InlineData(75.0, "B", 3.0)]
    [InlineData(70.0, "B-", 2.7)]
    [InlineData(65.0, "C+", 2.3)]
    [InlineData(60.0, "C", 2.0)]
    [InlineData(50.0, "D", 1.0)]
    [InlineData(49.9, "F", 0.0)]
    [InlineData(0.0, "F", 0.0)]
    public void Evaluate_ValidNumericScore_ShouldReturnExpectedLetterAndGradePoints(
        double score,
        string expectedLetter,
        double expectedPoints)
    {
        var result = GradeScale.Evaluate(score);

        result.LetterGrade.Should().Be(expectedLetter);
        result.GradePoints.Should().Be(expectedPoints);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(-50.0)]
    [InlineData(100.1)]
    [InlineData(150.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Evaluate_OutOfRangeScore_ShouldThrowArgumentOutOfRangeException(double invalidScore)
    {
        Action act = () => GradeScale.Evaluate(invalidScore);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void CalculateWeightedGpa_MultipleCoursesWithDifferentCredits_ShouldComputeCreditWeightedAverage()
    {
        var courses = new (double GradePoints, int Credits)[]
        {
            (4.0, 4), // 16.0
            (3.0, 3), //  9.0
            (3.3, 3)  //  9.9 -> total 34.9 / 10 = 3.49
        };

        var gpa = GradeScale.CalculateWeightedGpa(courses);

        gpa.Should().Be(3.49);
    }

    [Fact]
    public void CalculateWeightedGpa_EmptyOrZeroCredits_ShouldReturnZero()
    {
        GradeScale.CalculateWeightedGpa([]).Should().Be(0.0);
        GradeScale.CalculateWeightedGpa([(4.0, 0)]).Should().Be(0.0);
    }
}
