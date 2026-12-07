// SIMS.Infrastructure/Csv/LegacyCsvStudentAdapter.cs
// GoF Structural Pattern: Adapter.
// Adapts legacy semicolon-delimited CSV formats into modern domain entities.

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Csv;

public class LegacyCsvStudentAdapter : ICsvStreamParser
{
    private readonly ILogger<LegacyCsvStudentAdapter> _logger;

    public LegacyCsvStudentAdapter(ILogger<LegacyCsvStudentAdapter> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async IAsyncEnumerable<Student> StreamStudentsAsync(
        Stream csvStream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(csvStream);

        using var reader = new StreamReader(csvStream, leaveOpen: true);

        // Read legacy header
        string? header = await reader.ReadLineAsync(cancellationToken);
        if (header == null) yield break;

        int lineIndex = 1;
        string? line;
        while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
        {
            lineIndex++;
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Legacy format uses semicolon delimiter: ID;FullName;Email;GPA;Department
            var tokens = line.Split(';');
            if (tokens.Length >= 5)
            {
                Student? student = null;
                try
                {
                    var id = tokens[0].Trim();
                    var name = tokens[1].Trim();
                    var email = tokens[2].Trim();
                    var gpa = double.Parse(tokens[3].Trim(), CultureInfo.InvariantCulture);
                    var dept = tokens[4].Trim();
                    student = new Student(id, name, email, gpa, dept, DateTime.UtcNow);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Adapter: Failed to parse legacy line {Line}", lineIndex);
                }

                if (student != null)
                {
                    yield return student;
                }
            }
        }
    }
}
