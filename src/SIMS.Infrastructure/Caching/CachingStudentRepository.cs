// SIMS.Infrastructure/Caching/CachingStudentRepository.cs
// GoF Structural Pattern: Decorator.
// Transparently adds in-memory caching to student queries without violating SRP or modifying disk repository.

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Caching;

public class CachingStudentRepository : IStudentReader
{
    private readonly IStudentReader _innerReader;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CachingStudentRepository> _logger;
    private readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(10);

    public CachingStudentRepository(
        IStudentReader innerReader,
        IMemoryCache cache,
        ILogger<CachingStudentRepository> logger)
    {
        _innerReader = innerReader ?? throw new ArgumentNullException(nameof(innerReader));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Student?> GetByIdAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return null;

        var cacheKey = $"student_cache_{studentId.Trim().ToUpperInvariant()}";

        if (_cache.TryGetValue(cacheKey, out Student? cachedStudent))
        {
            _logger.LogDebug("[CACHE HIT] Retrieved student {StudentId} from memory cache.", studentId);
            return cachedStudent;
        }

        _logger.LogDebug("[CACHE MISS] Loading student {StudentId} from underlying storage.", studentId);
        var student = await _innerReader.GetByIdAsync(studentId);

        if (student != null)
        {
            _cache.Set(cacheKey, student, _cacheDuration);
        }

        return student;
    }

    public IAsyncEnumerable<Student> GetAllStreamAsync(CancellationToken cancellationToken = default)
    {
        return _innerReader.GetAllStreamAsync(cancellationToken);
    }

    public Task<int> CountAsync()
    {
        return _innerReader.CountAsync();
    }
}
