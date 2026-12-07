// SIMS.Domain/Abstractions/IStudentRepository.cs
// ISP: Segregated reader and writer interfaces for student persistence.
using SIMS.Domain.Entities;

namespace SIMS.Domain.Abstractions;

/// <summary>Read-only query operations (ISP: reporting clients depend only on this).</summary>
public interface IStudentReader
{
    Task<Student?> GetByIdAsync(string studentId);
    IAsyncEnumerable<Student> GetAllStreamAsync(CancellationToken cancellationToken = default);
    Task<int> CountAsync();
}

/// <summary>State-mutation operations (ISP: admin controllers depend on this).</summary>
public interface IStudentWriter
{
    Task<bool> AddAsync(Student student);
    Task<bool> UpdateAsync(Student student);
    Task<bool> DeleteAsync(string studentId);
}

/// <summary>Combined repository for implementations that satisfy both contracts.</summary>
public interface IStudentRepository : IStudentReader, IStudentWriter { }
