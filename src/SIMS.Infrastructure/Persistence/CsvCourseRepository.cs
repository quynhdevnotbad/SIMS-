// SIMS.Infrastructure/Persistence/CsvCourseRepository.cs
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence;

public class CsvCourseRepository : ICourseRepository
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly ILogger<CsvCourseRepository> _logger;
    private const string Header = "CourseCode,Title,Credits,DepartmentId,MaxCapacity,CurrentEnrollment";

    public CsvCourseRepository(string filePath, ILogger<CsvCourseRepository> logger)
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

    public async Task<Course?> GetByCodeAsync(string courseCode)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            return null;

        var targetCode = courseCode.Trim().ToUpperInvariant();
        await foreach (var course in GetAllStreamAsync())
        {
            if (course.CourseCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase))
                return course;
        }

        return null;
    }

    public async IAsyncEnumerable<Course> GetAllStreamAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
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
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var course = ParseCsvLine(line);
                if (course != null)
                {
                    yield return course;
                }
            }
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<int> CountAsync()
    {
        int count = 0;
        await foreach (var _ in GetAllStreamAsync())
        {
            count++;
        }
        return count;
    }

    public async Task<bool> AddAsync(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);

        await _fileLock.WaitAsync();
        try
        {
            EnsureHeaderExists();
            var line = FormatCsvLine(course);
            await File.AppendAllTextAsync(_filePath, line + Environment.NewLine);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to append course {CourseCode}", course.CourseCode);
            return false;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<bool> UpdateAsync(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);

        await _fileLock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath)) return false;

            var lines = await File.ReadAllLinesAsync(_filePath);
            var updatedLines = new List<string>(lines.Length);
            bool found = false;

            if (lines.Length > 0)
                updatedLines.Add(lines[0]);

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(',');
                if (parts.Length > 0 && parts[0].Trim().Equals(course.CourseCode, StringComparison.OrdinalIgnoreCase))
                {
                    updatedLines.Add(FormatCsvLine(course));
                    found = true;
                }
                else
                {
                    updatedLines.Add(line);
                }
            }

            if (found)
            {
                await File.WriteAllLinesAsync(_filePath, updatedLines);
            }

            return found;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<bool> DeleteAsync(string courseCode)
    {
        if (string.IsNullOrWhiteSpace(courseCode)) return false;

        await _fileLock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath)) return false;

            var lines = await File.ReadAllLinesAsync(_filePath);
            var kept = new List<string>(lines.Length);
            bool deleted = false;

            if (lines.Length > 0) kept.Add(lines[0]);

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(',');
                if (parts.Length > 0 && parts[0].Trim().Equals(courseCode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    deleted = true;
                }
                else
                {
                    kept.Add(line);
                }
            }

            if (deleted)
            {
                await File.WriteAllLinesAsync(_filePath, kept);
            }

            return deleted;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private static string FormatCsvLine(Course c)
    {
        return $"{c.CourseCode},{c.Title},{c.Credits},{c.DepartmentId},{c.MaxCapacity},{c.CurrentEnrollment}";
    }

    private Course? ParseCsvLine(string line)
    {
        try
        {
            var parts = line.Split(',');
            if (parts.Length < 5) return null;

            var code = parts[0].Trim();
            var title = parts[1].Trim();
            var credits = int.Parse(parts[2].Trim());
            var dept = parts[3].Trim();
            var maxCap = int.Parse(parts[4].Trim());
            int current = parts.Length >= 6 ? int.Parse(parts[5].Trim()) : 0;

            var course = new Course(code, title, credits, dept, maxCap);
            for (int i = 0; i < current; i++)
            {
                if (course.HasCapacity)
                    course.IncrementEnrollment();
            }
            return course;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse course CSV line: '{Line}'", line);
            return null;
        }
    }
}
