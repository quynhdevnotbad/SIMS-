// SIMS.Tests.Unit/Patterns/CachingDecoratorTests.cs
// Verifies GoF Decorator contract on CachingStudentRepository: cache miss/hit delegation,
// key normalization, null handling, write-side eviction, and streaming/count passthrough.

using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Caching;
using Xunit;

namespace SIMS.Tests.Unit.Patterns;

public class CachingDecoratorTests
{
    private readonly Mock<IStudentReader> _mockInner;
    private readonly IMemoryCache _memoryCache;
    private readonly Mock<ILogger<CachingStudentRepository>> _mockLogger;
    private readonly CachingStudentRepository _decorator;

    public CachingDecoratorTests()
    {
        _mockInner = new Mock<IStudentReader>();
        _memoryCache = new MemoryCache(new MemoryCacheOptions());
        _mockLogger = new Mock<ILogger<CachingStudentRepository>>();

        _decorator = new CachingStudentRepository(_mockInner.Object, _memoryCache, _mockLogger.Object);
    }

    [Fact]
    public async Task GetByIdAsync_FirstCallQueriesStorage_SecondCallQueriesCache()
    {
        // Arrange (aligned with seeded demo student SV2026001 / Nguyễn Minh Khôi, GPA 4.00)
        var student = new Student("SV2026001", "Nguyễn Minh Khôi", "student@sims.local", 4.00, "DEP-CS", DateTime.UtcNow);
        _mockInner.Setup(r => r.GetByIdAsync("SV2026001")).ReturnsAsync(student);

        // Act - Call 1 (Cache miss, queries inner) & Call 2 (Cache hit, zero inner calls)
        var result1 = await _decorator.GetByIdAsync("SV2026001");
        var result2 = await _decorator.GetByIdAsync("SV2026001");

        // Assert
        result1.Should().BeSameAs(student);
        result2.Should().BeSameAs(student);
        _mockInner.Verify(r => r.GetByIdAsync("SV2026001"), Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_NormalizesCaseAndWhitespaceForCacheKey()
    {
        // Arrange
        var student = new Student("SV2026001", "Nguyễn Minh Khôi", "student@sims.local", 4.00, "DEP-CS", DateTime.UtcNow);
        _mockInner.Setup(r => r.GetByIdAsync(It.IsAny<string>())).ReturnsAsync(student);

        // Act
        var first = await _decorator.GetByIdAsync("SV2026001");
        var second = await _decorator.GetByIdAsync("  sv2026001  ");

        // Assert
        first.Should().BeSameAs(student);
        second.Should().BeSameAs(student);
        _mockInner.Verify(r => r.GetByIdAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_WhenStudentNotFound_DoesNotCacheNullAndRequeriesInner()
    {
        // Arrange
        _mockInner.Setup(r => r.GetByIdAsync("SV9999999")).ReturnsAsync((Student?)null);

        // Act
        var first = await _decorator.GetByIdAsync("SV9999999");
        var second = await _decorator.GetByIdAsync("SV9999999");

        // Assert
        first.Should().BeNull();
        second.Should().BeNull();
        _mockInner.Verify(r => r.GetByIdAsync("SV9999999"), Times.Exactly(2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetByIdAsync_WhenIdIsBlank_ReturnsNullWithoutCallingInner(string blankId)
    {
        // Act
        var result = await _decorator.GetByIdAsync(blankId);

        // Assert
        result.Should().BeNull();
        _mockInner.Verify(r => r.GetByIdAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_AfterCacheEviction_ReloadsUpdatedStudentFromInner()
    {
        // Arrange
        var original = new Student("SV2026001", "Nguyễn Minh Khôi", "student@sims.local", 4.00, "DEP-CS", DateTime.UtcNow);
        var updated = new Student("SV2026001", "Nguyễn Minh Khôi", "student@sims.local", 3.70, "DEP-CS", DateTime.UtcNow);
        _mockInner.SetupSequence(r => r.GetByIdAsync("SV2026001"))
            .ReturnsAsync(original)
            .ReturnsAsync(updated);

        // Act - Warm cache, simulate write-side invalidation (EfStudentRepository.InvalidateCache), re-read
        var beforeEviction = await _decorator.GetByIdAsync("SV2026001");
        _memoryCache.Remove("student_cache_SV2026001");
        var afterEviction = await _decorator.GetByIdAsync("SV2026001");

        // Assert
        beforeEviction!.Gpa.Should().Be(4.00);
        afterEviction!.Gpa.Should().Be(3.70);
        _mockInner.Verify(r => r.GetByIdAsync("SV2026001"), Times.Exactly(2));
    }

    [Fact]
    public async Task GetAllStreamAsync_DelegatesDirectlyToInnerReader()
    {
        // Arrange
        var seeded = new[]
        {
            new Student("SV2026001", "Nguyễn Minh Khôi", "student@sims.local", 4.00, "DEP-CS", DateTime.UtcNow),
            new Student("SV2026002", "Nguyễn Văn An", "an.nv@sims.local", 3.45, "DEP-CS", DateTime.UtcNow)
        };
        _mockInner.Setup(r => r.GetAllStreamAsync(It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(seeded));

        // Act
        var streamed = new List<Student>();
        await foreach (var s in _decorator.GetAllStreamAsync())
        {
            streamed.Add(s);
        }

        // Assert
        streamed.Should().HaveCount(2);
        streamed.Select(s => s.StudentId).Should().ContainInOrder("SV2026001", "SV2026002");
        _mockInner.Verify(r => r.GetAllStreamAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CountAsync_DelegatesDirectlyToInnerReader()
    {
        // Arrange
        _mockInner.Setup(r => r.CountAsync()).ReturnsAsync(10005);

        // Act
        var count = await _decorator.CountAsync();

        // Assert
        count.Should().Be(10005);
        _mockInner.Verify(r => r.CountAsync(), Times.Once);
    }

    private static async IAsyncEnumerable<Student> ToAsyncEnumerable(IEnumerable<Student> items)
    {
        foreach (var item in items)
        {
            await Task.Yield();
            yield return item;
        }
    }
}
