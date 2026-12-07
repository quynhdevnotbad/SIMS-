// SIMS.Domain/Abstractions/ICsvStreamParser.cs
// Abstraction for streaming CSV data in O(1) memory buffer space.
using SIMS.Domain.Entities;

namespace SIMS.Domain.Abstractions;

public interface ICsvStreamParser
{
    IAsyncEnumerable<Student> StreamStudentsAsync(Stream csvStream, CancellationToken cancellationToken = default);
}
