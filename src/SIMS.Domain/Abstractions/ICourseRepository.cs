// SIMS.Domain/Abstractions/ICourseRepository.cs
using SIMS.Domain.Entities;

namespace SIMS.Domain.Abstractions;

public interface ICourseReader
{
    Task<Course?> GetByCodeAsync(string courseCode);
    IAsyncEnumerable<Course> GetAllStreamAsync(CancellationToken cancellationToken = default);
    Task<int> CountAsync();
}

public interface ICourseWriter
{
    Task<bool> AddAsync(Course course);
    Task<bool> UpdateAsync(Course course);
    Task<bool> DeleteAsync(string courseCode);
}

public interface ICourseRepository : ICourseReader, ICourseWriter { }
