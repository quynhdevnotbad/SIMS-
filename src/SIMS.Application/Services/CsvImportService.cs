// SIMS.Application/Services/CsvImportService.cs
// Demonstrates O(1) memory streaming CSV pipeline and O(n) algorithmic duplicate detection via HashSet.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Application.Services;

public class CsvImportService : ICsvImportService
{
    private readonly ICsvStreamParser _csvParser;
    private readonly IStudentReader _studentReader;
    private readonly IStudentWriter _studentWriter;
    private readonly IValidator<StudentDto> _validator;
    private readonly ILogger<CsvImportService> _logger;

    public CsvImportService(
        ICsvStreamParser csvParser,
        IStudentReader studentReader,
        IStudentWriter studentWriter,
        IValidator<StudentDto> validator,
        ILogger<CsvImportService> logger)
    {
        _csvParser = csvParser ?? throw new ArgumentNullException(nameof(csvParser));
        _studentReader = studentReader ?? throw new ArgumentNullException(nameof(studentReader));
        _studentWriter = studentWriter ?? throw new ArgumentNullException(nameof(studentWriter));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<CsvImportSummaryDto> ImportStudentsFromCsvAsync(
        Stream csvStream,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var summary = new CsvImportSummaryDto();

        // O(1) membership hash sets for fast linear duplicate detection
        var batchEmailIndex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var batchIdIndex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Pre-populate with existing emails and IDs from persistence
        await foreach (var existing in _studentReader.GetAllStreamAsync().WithCancellation(cancellationToken))
        {
            batchEmailIndex.Add(existing.Email);
            batchIdIndex.Add(existing.StudentId);
        }

        try
        {
            await foreach (var student in _csvParser.StreamStudentsAsync(csvStream, cancellationToken))
            {
                summary.TotalRead++;

                // 1. Check for duplicates in O(1) lookup
                if (batchIdIndex.Contains(student.StudentId))
                {
                    summary.DuplicateCount++;
                    summary.ErrorLog.Add($"Row {summary.TotalRead}: Duplicate StudentId '{student.StudentId}' skipped.");
                    continue;
                }

                if (batchEmailIndex.Contains(student.Email))
                {
                    summary.DuplicateCount++;
                    summary.ErrorLog.Add($"Row {summary.TotalRead}: Duplicate Email '{student.Email}' skipped.");
                    continue;
                }

                // 2. Validate DTO
                var dto = new StudentDto
                {
                    StudentId = student.StudentId,
                    FullName = student.FullName,
                    Email = student.Email,
                    Gpa = student.Gpa,
                    DepartmentId = student.DepartmentId,
                    EnrollmentDate = student.EnrollmentDate
                };

                var validation = await _validator.ValidateAsync(dto);
                if (!validation.IsValid)
                {
                    summary.CorruptCount++;
                    summary.ErrorLog.Add($"Row {summary.TotalRead}: Validation error - {string.Join(", ", validation.Errors)}");
                    continue;
                }

                // 3. Persist valid student record
                var added = await _studentWriter.AddAsync(student);
                if (added)
                {
                    batchIdIndex.Add(student.StudentId);
                    batchEmailIndex.Add(student.Email);
                    summary.ImportedCount++;
                }
                else
                {
                    summary.CorruptCount++;
                    summary.ErrorLog.Add($"Row {summary.TotalRead}: Storage append failed for '{student.StudentId}'.");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error occurred during CSV ingestion.");
            summary.ErrorLog.Add($"Pipeline error: {ex.Message}");
        }

        stopwatch.Stop();
        summary.ElapsedDuration = stopwatch.Elapsed;
        _logger.LogInformation("CSV Import completed: Total={Total}, Imported={Imported}, Duplicates={Duplicates}, Corrupt={Corrupt} in {ElapsedMs}ms",
            summary.TotalRead, summary.ImportedCount, summary.DuplicateCount, summary.CorruptCount, summary.ElapsedDuration.TotalMilliseconds);

        return summary;
    }
}
