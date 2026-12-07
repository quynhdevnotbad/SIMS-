// SIMS.Infrastructure/Persistence/CsvEnrollmentRepository.cs
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence;

public class CsvEnrollmentRepository : IEnrollmentRepository
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly ILogger<CsvEnrollmentRepository> _logger;
    private const string Header = "StudentId,CourseCode,EnrolledAt,Status";

    public CsvEnrollmentRepository(string filePath, ILogger<CsvEnrollmentRepository> logger)
    {
        _filePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        EnsureHeaderExists();
    }

    private void EnsureHeaderExists()
    {
        if (!File.Exists(_filePath) || new FileInfo(_filePath).Length == 0)
        {
            File.WriteAllText(_filePath, Header + Environment.NewLine);
        }
    }

    public async Task<Enrollment?> GetAsync(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId) || string.IsNullOrWhiteSpace(courseCode))
            return null;

        var sid = studentId.Trim().ToUpperInvariant();
        var cid = courseCode.Trim().ToUpperInvariant();

        await foreach (var item in GetAllStreamAsync())
        {
            if (item.StudentId.Equals(sid, StringComparison.OrdinalIgnoreCase) &&
                item.CourseCode.Equals(cid, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }

    public async IAsyncEnumerable<Enrollment> GetByStudentStreamAsync(string studentId, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var sid = studentId.Trim().ToUpperInvariant();
        await foreach (var item in GetAllStreamAsync(cancellationToken))
        {
            if (item.StudentId.Equals(sid, StringComparison.OrdinalIgnoreCase))
                yield return item;
        }
    }

    public async IAsyncEnumerable<Enrollment> GetByCourseStreamAsync(string courseCode, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var cid = courseCode.Trim().ToUpperInvariant();
        await foreach (var item in GetAllStreamAsync(cancellationToken))
        {
            if (item.CourseCode.Equals(cid, StringComparison.OrdinalIgnoreCase))
                yield return item;
        }
    }

    public async IAsyncEnumerable<Enrollment> GetAllStreamAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await _fileLock.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_filePath))
                yield break;

            using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);

            string? header = await reader.ReadLineAsync(cancellationToken);
            if (header == null)
                yield break;

            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                var enrollment = ParseCsvLine(line);
                if (enrollment != null)
                {
                    yield return enrollment;
                }
            }
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<int> CountByCourseAsync(string courseCode)
    {
        int count = 0;
        await foreach (var _ in GetByCourseStreamAsync(courseCode))
        {
            count++;
        }
        return count;
    }

    public async Task<bool> AddAsync(Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        await _fileLock.WaitAsync();
        try
        {
            EnsureHeaderExists();
            var line = $"{enrollment.StudentId},{enrollment.CourseCode},{enrollment.EnrolledAt:O},{enrollment.Status}";
            await File.AppendAllTextAsync(_filePath, line + Environment.NewLine);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to append enrollment ({StudentId}, {CourseCode})", enrollment.StudentId, enrollment.CourseCode);
            return false;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<bool> RemoveAsync(string studentId, string courseCode)
    {
        await _fileLock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath)) return false;

            var lines = await File.ReadAllLinesAsync(_filePath);
            var kept = new List<string>(lines.Length);
            bool removed = false;

            if (lines.Length > 0) kept.Add(lines[0]);

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(',');
                if (parts.Length >= 2 &&
                    parts[0].Trim().Equals(studentId.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    parts[1].Trim().Equals(courseCode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    removed = true;
                }
                else
                {
                    kept.Add(line);
                }
            }

            if (removed)
            {
                await File.WriteAllLinesAsync(_filePath, kept);
            }

            return removed;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private Enrollment? ParseCsvLine(string line)
    {
        try
        {
            var parts = line.Split(',');
            if (parts.Length < 2) return null;

            var sid = parts[0].Trim();
            var cid = parts[1].Trim();

            return new Enrollment(sid, cid);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse enrollment CSV line: '{Line}'", line);
            return null;
        }
    }
}
