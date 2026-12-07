// SIMS.Application/Validators/Validators.cs
// SRP: Decouples domain and DTO validation logic from business services and entities.

using SIMS.Application.DTOs;

namespace SIMS.Application.Validators;

public interface IValidator<T>
{
    ValidationResult Validate(T instance);
    Task<ValidationResult> ValidateAsync(T instance) => Task.FromResult(Validate(instance));
}

public class StudentDtoValidator : IValidator<StudentDto>
{
    public ValidationResult Validate(StudentDto dto)
    {
        var result = new ValidationResult();

        if (dto == null)
        {
            result.Errors.Add("Student payload cannot be null.");
            return result;
        }

        if (string.IsNullOrWhiteSpace(dto.StudentId))
            result.Errors.Add("Student ID is required.");
        else if (dto.StudentId.Trim().Length < 3)
            result.Errors.Add("Student ID must be at least 3 characters.");

        if (string.IsNullOrWhiteSpace(dto.FullName))
            result.Errors.Add("Full name is required.");
        else if (dto.FullName.Trim().Length < 2)
            result.Errors.Add("Full name must be at least 2 characters.");

        if (string.IsNullOrWhiteSpace(dto.Email))
            result.Errors.Add("Email address is required.");
        else if (!dto.Email.Contains('@') || !dto.Email.Contains('.'))
            result.Errors.Add("Email address format is invalid.");

        if (dto.Gpa < 0.0 || dto.Gpa > 4.0)
            result.Errors.Add("GPA must be between 0.0 and 4.0.");

        if (string.IsNullOrWhiteSpace(dto.DepartmentId))
            result.Errors.Add("Department ID is required.");

        return result;
    }
}

public class CourseDtoValidator : IValidator<CourseDto>
{
    public ValidationResult Validate(CourseDto dto)
    {
        var result = new ValidationResult();

        if (dto == null)
        {
            result.Errors.Add("Course payload cannot be null.");
            return result;
        }

        if (string.IsNullOrWhiteSpace(dto.CourseCode))
            result.Errors.Add("Course code is required.");

        if (string.IsNullOrWhiteSpace(dto.Title))
            result.Errors.Add("Course title is required.");

        if (dto.Credits < 1 || dto.Credits > 12)
            result.Errors.Add("Course credits must be between 1 and 12.");

        if (dto.MaxCapacity < 1)
            result.Errors.Add("Maximum capacity must be at least 1.");

        if (string.IsNullOrWhiteSpace(dto.DepartmentId))
            result.Errors.Add("Department ID is required.");

        return result;
    }
}
