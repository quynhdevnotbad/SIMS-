// SIMS.Infrastructure/Persistence/Ef/EfBatchCsvImportService.cs
// Implements ICsvImportService using O(1) memory streaming + batched EF Core transactions (1000 rows/SaveChanges).
// Zero modifications to SIMS.Domain or SIMS.Application.

using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;

namespace SIMS.Infrastructure.Persistence.Ef;

public class EfBatchCsvImportService : ICsvImportService
{
    public const int DefaultBatchSize = 1000;

    private readonly SimsDbContext _db;
    private readonly ICsvStreamParser _csvParser;
    private readonly IValidator<StudentDto> _validator;
    private readonly IMemoryCache _cache;
    private readonly ILogger<EfBatchCsvImportService> _logger;
    private readonly int _batchSize;

    public EfBatchCsvImportService(
        SimsDbContext db,
        ICsvStreamParser csvParser,
        IValidator<StudentDto> validator,
        IMemoryCache cache,
        ILogger<EfBatchCsvImportService> logger,
        int batchSize = DefaultBatchSize)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _csvParser = csvParser ?? throw new ArgumentNullException(nameof(csvParser));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _batchSize = batchSize > 0 ? batchSize : DefaultBatchSize;
    }

    public async Task<CsvImportSummaryDto> ImportStudentsFromCsvAsync(
        Stream csvStream,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var summary = new CsvImportSummaryDto();

        // O(1) lookup hash sets for linear O(n) duplicate detection
        var existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existingEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await foreach (var pair in _db.Students
            .AsNoTracking()
            .Select(s => new { s.StudentId, s.Email })
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            existingIds.Add(pair.StudentId);
            existingEmails.Add(pair.Email);
        }

        var pendingBatch = new List<StudentRecord>(_batchSize);
        var previousAutoDetect = _db.ChangeTracker.AutoDetectChangesEnabled;
        _db.ChangeTracker.AutoDetectChangesEnabled = false;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await foreach (var student in _csvParser.StreamStudentsAsync(csvStream, cancellationToken))
            {
                summary.TotalRead++;

                if (existingIds.Contains(student.StudentId))
                {
                    summary.DuplicateCount++;
                    if (summary.ErrorLog.Count < 100)
                        summary.ErrorLog.Add($"Row {summary.TotalRead}: Duplicate StudentId '{student.StudentId}' skipped.");
                    continue;
                }

                if (existingEmails.Contains(student.Email))
                {
                    summary.DuplicateCount++;
                    if (summary.ErrorLog.Count < 100)
                        summary.ErrorLog.Add($"Row {summary.TotalRead}: Duplicate Email '{student.Email}' skipped.");
                    continue;
                }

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
                    if (summary.ErrorLog.Count < 100)
                        summary.ErrorLog.Add($"Row {summary.TotalRead}: Validation error - {string.Join(", ", validation.Errors)}");
                    continue;
                }

                pendingBatch.Add(EfStudentRepository.MapToRecord(student));
                existingIds.Add(student.StudentId);
                existingEmails.Add(student.Email);
                summary.ImportedCount++;

                if (pendingBatch.Count >= _batchSize)
                {
                    await FlushBatchAsync(pendingBatch, cancellationToken);
                }
            }

            if (pendingBatch.Count > 0)
            {
                await FlushBatchAsync(pendingBatch, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Batched CSV import failed; transaction rolled back.");
            summary.ImportedCount = 0;
            summary.ErrorLog.Add($"Pipeline error: {ex.Message}");
        }
        finally
        {
            _db.ChangeTracker.AutoDetectChangesEnabled = previousAutoDetect;
            _db.ChangeTracker.Clear();
        }

        stopwatch.Stop();
        summary.ElapsedDuration = stopwatch.Elapsed;
        _logger.LogInformation(
            "EF Batch CSV Import completed: Total={Total}, Imported={Imported}, Duplicates={Duplicates}, Corrupt={Corrupt}, BatchSize={BatchSize} in {ElapsedMs}ms",
            summary.TotalRead, summary.ImportedCount, summary.DuplicateCount, summary.CorruptCount, _batchSize, summary.ElapsedDuration.TotalMilliseconds);

        return summary;
    }

    private async Task FlushBatchAsync(List<StudentRecord> batch, CancellationToken cancellationToken)
    {
        await _db.Students.AddRangeAsync(batch, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        foreach (var rec in batch)
        {
            _cache.Remove($"student_cache_{rec.StudentId.Trim().ToUpperInvariant()}");
        }
        _db.ChangeTracker.Clear();
        batch.Clear();
    }
}
