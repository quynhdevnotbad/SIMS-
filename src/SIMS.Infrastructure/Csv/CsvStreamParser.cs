// SIMS.Infrastructure/Csv/CsvStreamParser.cs
// Demonstrates DIP: High throughput streaming CSV parser maintaining O(1) buffer space.

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Csv;

public class CsvStreamParser : ICsvStreamParser
{
    private readonly ILogger<CsvStreamParser> _logger;

    public CsvStreamParser(ILogger<CsvStreamParser> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async IAsyncEnumerable<Student> StreamStudentsAsync(
        Stream csvStream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(csvStream);

        using var reader = new StreamReader(csvStream, leaveOpen: true);

        // Read header line
        string? header = await reader.ReadLineAsync(cancellationToken);
        if (header == null)
            yield break;

        int lineNumber = 1;
        string? line;
        while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var student = ParseLine(line, lineNumber);
            if (student != null)
            {
                yield return student;
            }
        }
    }

    private Student? ParseLine(string line, int lineNumber)
    {
        try
        {
            var tokens = line.Split(',');
            if (tokens.Length < 5)
            {
                _logger.LogWarning("Line {LineNumber}: insufficient columns ({Count}) in '{Line}'",
                    lineNumber, tokens.Length, line);
                return null;
            }

            var id = tokens[0].Trim();
            var name = tokens[1].Trim();
            var email = tokens[2].Trim();
            var gpa = double.Parse(tokens[3].Trim(), CultureInfo.InvariantCulture);
            var dept = tokens[4].Trim();
            var date = tokens.Length >= 6 && DateTime.TryParse(tokens[5].Trim(), out var dt) ? dt : DateTime.UtcNow;

            return new Student(id, name, email, gpa, dept, date);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Line {LineNumber}: failed to parse tokens in line '{Line}'", lineNumber, line);
            return null;
        }
    }
}
