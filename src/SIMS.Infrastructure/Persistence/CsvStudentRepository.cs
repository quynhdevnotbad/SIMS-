// SIMS.Infrastructure/Persistence/CsvStudentRepository.cs
// ISP & DIP: Implements IStudentRepository with SemaphoreSlim(1,1) concurrency control.

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Persistence;

public class CsvStudentRepository : IStudentRepository
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly ILogger<CsvStudentRepository> _logger;
    private const string Header = "StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate";

    public CsvStudentRepository(string filePath, ILogger<CsvStudentRepository> logger)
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

    public async Task<Student?> GetByIdAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return null;

        var targetId = studentId.Trim().ToUpperInvariant();

        await foreach (var student in GetAllStreamAsync())
        {
            if (student.StudentId.Equals(targetId, StringComparison.OrdinalIgnoreCase))
                return student;
        }

        return null;
    }

    public async IAsyncEnumerable<Student> GetAllStreamAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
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

                var student = ParseCsvLine(line);
                if (student != null)
                {
                    yield return student;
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

    public async Task<bool> AddAsync(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        await _fileLock.WaitAsync();
        try
        {
            EnsureHeaderExists();

            var line = FormatCsvLine(student);
            await File.AppendAllTextAsync(_filePath, line + Environment.NewLine);
            _logger.LogDebug("Appended student {StudentId} to {FilePath}", student.StudentId, _filePath);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to append student {StudentId} to {FilePath}", student.StudentId, _filePath);
            return false;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task<bool> UpdateAsync(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        await _fileLock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath))
                return false;

            var lines = await File.ReadAllLinesAsync(_filePath);
            var updatedLines = new List<string>(lines.Length);
            bool found = false;

            if (lines.Length > 0)
                updatedLines.Add(lines[0]); // Header

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(',');
                if (parts.Length > 0 && parts[0].Trim().Equals(student.StudentId, StringComparison.OrdinalIgnoreCase))
                {
                    updatedLines.Add(FormatCsvLine(student));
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

    public async Task<bool> DeleteAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return false;

        await _fileLock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath))
                return false;

            var lines = await File.ReadAllLinesAsync(_filePath);
            var keptLines = new List<string>(lines.Length);
            bool deleted = false;

            if (lines.Length > 0)
                keptLines.Add(lines[0]); // Header

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(',');
                if (parts.Length > 0 && parts[0].Trim().Equals(studentId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    deleted = true;
                }
                else
                {
                    keptLines.Add(line);
                }
            }

            if (deleted)
            {
                await File.WriteAllLinesAsync(_filePath, keptLines);
            }

            return deleted;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private static string FormatCsvLine(Student student)
    {
        return $"{student.StudentId},{student.FullName},{student.Email},{student.Gpa.ToString("F2", CultureInfo.InvariantCulture)},{student.DepartmentId},{student.EnrollmentDate:O}";
    }

    private Student? ParseCsvLine(string line)
    {
        try
        {
            var parts = line.Split(',');
            if (parts.Length < 6)
                return null;

            var id = parts[0].Trim();
            var name = parts[1].Trim();
            var email = parts[2].Trim();
            var gpa = double.Parse(parts[3].Trim(), CultureInfo.InvariantCulture);
            var dept = parts[4].Trim();
            var date = DateTime.TryParse(parts[5].Trim(), out var dt) ? dt : DateTime.UtcNow;

            return new Student(id, name, email, gpa, dept, date);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse CSV student line: '{Line}'", line);
            return null;
        }
    }
}
