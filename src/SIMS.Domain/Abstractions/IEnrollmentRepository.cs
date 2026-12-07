// SIMS.Domain/Abstractions/IEnrollmentRepository.cs
using SIMS.Domain.Entities;

namespace SIMS.Domain.Abstractions;

public interface IEnrollmentReader
{
    Task<Enrollment?> GetAsync(string studentId, string courseCode);
    IAsyncEnumerable<Enrollment> GetByStudentStreamAsync(string studentId, CancellationToken cancellationToken = default);
    IAsyncEnumerable<Enrollment> GetByCourseStreamAsync(string courseCode, CancellationToken cancellationToken = default);
    IAsyncEnumerable<Enrollment> GetAllStreamAsync(CancellationToken cancellationToken = default);
    Task<int> CountByCourseAsync(string courseCode);
}

public interface IEnrollmentWriter
{
    Task<bool> AddAsync(Enrollment enrollment);
    Task<bool> RemoveAsync(string studentId, string courseCode);
}

public interface IEnrollmentRepository : IEnrollmentReader, IEnrollmentWriter { }
