// SIMS.Domain/Entities/Person.cs
// Demonstrates OOP Encapsulation, Inheritance base, and Polymorphism.

namespace SIMS.Domain.Entities;

public abstract class Person
{
    private string _email = string.Empty;

    public string Id { get; protected set; } = string.Empty;
    public string FullName { get; protected set; } = string.Empty;

    public string Email
    {
        get => _email;
        protected set
        {
            if (string.IsNullOrWhiteSpace(value) || !value.Contains('@'))
                throw new ArgumentException("Invalid email format.", nameof(Email));
            _email = value.Trim().ToLowerInvariant();
        }
    }

    protected Person() { }

    protected Person(string id, string fullName, string email)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Person ID cannot be empty.", nameof(id));
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentNullException(nameof(fullName), "Full name cannot be null.");

        Id = id.Trim().ToUpperInvariant();
        FullName = fullName.Trim();
        Email = email;
    }

    /// <summary>
    /// Polymorphic method overridden by derived roles without type-switching.
    /// </summary>
    public abstract string GetRole();
}
