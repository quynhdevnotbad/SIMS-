// SIMS.Domain/Exceptions/DomainExceptions.cs
// Domain specific custom exceptions enforcing clean architectural boundaries.

namespace SIMS.Domain.Exceptions;

public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
    public DomainException(string message, Exception innerException) : base(message, innerException) { }
}

public class EntityNotFoundException : DomainException
{
    public EntityNotFoundException(string entityName, string identifier)
        : base($"{entityName} with identifier '{identifier}' was not found.") { }
}

public class EntityAlreadyExistsException : DomainException
{
    public EntityAlreadyExistsException(string entityName, string identifier)
        : base($"{entityName} with identifier '{identifier}' already exists.") { }
}

public class CourseFullException : DomainException
{
    public CourseFullException(string courseCode, int capacity)
        : base($"Course '{courseCode}' has reached maximum enrollment capacity ({capacity}).") { }
}

public class IneligibleEnrollmentException : DomainException
{
    public IneligibleEnrollmentException(string studentId, string courseCode, string reason)
        : base($"Student '{studentId}' is ineligible for course '{courseCode}': {reason}") { }
}
