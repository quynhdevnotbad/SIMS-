// SIMS.Infrastructure/Grading/GradeScale.cs
// Pure, testable grading conversion rules (0-100 numeric score -> LetterGrade & 4.0 GradePoints + weighted GPA).

namespace SIMS.Infrastructure.Grading;

public readonly record struct GradeConversionResult(string LetterGrade, double GradePoints);

public static class GradeScale
{
    public static GradeConversionResult Evaluate(double numericScore)
    {
        if (double.IsNaN(numericScore) || double.IsInfinity(numericScore) || numericScore < 0.0 || numericScore > 100.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(numericScore),
                numericScore,
                "Numeric score must be between 0 and 100.");
        }

        return numericScore switch
        {
            >= 90.0 => new GradeConversionResult("A", 4.0),
            >= 85.0 => new GradeConversionResult("A-", 3.7),
            >= 80.0 => new GradeConversionResult("B+", 3.3),
            >= 75.0 => new GradeConversionResult("B", 3.0),
            >= 70.0 => new GradeConversionResult("B-", 2.7),
            >= 65.0 => new GradeConversionResult("C+", 2.3),
            >= 60.0 => new GradeConversionResult("C", 2.0),
            >= 50.0 => new GradeConversionResult("D", 1.0),
            _ => new GradeConversionResult("F", 0.0)
        };
    }

    public static double CalculateWeightedGpa(IEnumerable<(double GradePoints, int Credits)> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        double weightedSum = 0.0;
        int totalCredits = 0;

        foreach (var (points, credits) in items)
        {
            if (credits <= 0)
                continue;
            weightedSum += points * credits;
            totalCredits += credits;
        }

        if (totalCredits == 0)
            return 0.0;

        return Math.Round(weightedSum / totalCredits, 2, MidpointRounding.AwayFromZero);
    }
}
