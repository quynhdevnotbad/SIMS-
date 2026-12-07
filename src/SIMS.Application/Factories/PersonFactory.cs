// SIMS.Application/Factories/PersonFactory.cs
// GoF Creational Pattern: Factory Method.
// Encapsulates polymorphic instantiation of Person subclasses based on role discriminator.

using SIMS.Application.DTOs;
using SIMS.Domain.Entities;

namespace SIMS.Application.Factories;

public interface IPersonFactory
{
    Person CreatePerson(string role, PersonDto dto);
}

public class PersonFactory : IPersonFactory
{
    public Person CreatePerson(string role, PersonDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        if (string.IsNullOrWhiteSpace(role))
            throw new ArgumentException("Role discriminator cannot be empty.", nameof(role));

        return role.Trim().ToUpperInvariant() switch
        {
            "STUDENT" => new Student(
                dto.Code,
                dto.FullName,
                dto.Email,
                dto.Gpa,
                dto.DepartmentId,
                DateTime.UtcNow),

            "FACULTY" => new Faculty(
                dto.Code,
                dto.FullName,
                dto.Email,
                dto.DepartmentId),

            "ADMIN" or "ADMINISTRATOR" => new Administrator(
                dto.Code,
                dto.FullName,
                dto.Email,
                dto.DepartmentId),

            _ => throw new ArgumentException($"Unsupported user role discriminator: '{role}'.", nameof(role))
        };
    }
}
