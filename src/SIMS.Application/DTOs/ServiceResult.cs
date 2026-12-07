// SIMS.Application/DTOs/ServiceResult.cs
namespace SIMS.Application.DTOs;

public class ServiceResult<T>
{
    public bool Success { get; }
    public T? Data { get; }
    public string? ErrorMessage { get; }
    public IReadOnlyList<string> Errors { get; }

    private ServiceResult(bool success, T? data, string? errorMessage, IEnumerable<string>? errors = null)
    {
        Success = success;
        Data = data;
        ErrorMessage = errorMessage;
        Errors = errors?.ToList().AsReadOnly() ?? (errorMessage != null ? new List<string> { errorMessage }.AsReadOnly() : new List<string>().AsReadOnly());
    }

    public static ServiceResult<T> Ok(T data) => new(true, data, null);
    public static ServiceResult<T> Fail(string errorMessage) => new(false, default, errorMessage);
    public static ServiceResult<T> Fail(IEnumerable<string> errors) =>
        new(false, default, string.Join("; ", errors), errors);
}

public class ValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = new();

    public static ValidationResult Valid() => new();
    public static ValidationResult Invalid(string error)
    {
        var result = new ValidationResult();
        result.Errors.Add(error);
        return result;
    }
    public static ValidationResult Invalid(IEnumerable<string> errors)
    {
        var result = new ValidationResult();
        result.Errors.AddRange(errors);
        return result;
    }
}
