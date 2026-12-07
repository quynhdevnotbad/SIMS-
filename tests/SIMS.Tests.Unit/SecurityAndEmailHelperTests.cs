// SIMS.Tests.Unit/SecurityAndEmailHelperTests.cs
// Unit tests for SecurePasswordGenerator (cryptographic strength) and MailKitSmtpEmailSender demo-domain guard.

using FluentAssertions;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;

namespace SIMS.Tests.Unit;

public class SecurityAndEmailHelperTests
{
    [Fact]
    public void SecurePasswordGenerator_ShouldMeetMinimumLengthAndCharacterDiversity()
    {
        var generated = new HashSet<string>();
        for (int i = 0; i < 20; i++)
        {
            var pw = SecurePasswordGenerator.Generate(14);
            pw.Length.Should().Be(14);
            pw.Any(char.IsUpper).Should().BeTrue();
            pw.Any(char.IsLower).Should().BeTrue();
            pw.Any(char.IsDigit).Should().BeTrue();
            pw.Any(ch => !char.IsLetterOrDigit(ch)).Should().BeTrue();
            generated.Add(pw);
        }

        // Enforce minimum length >= 12 even when smaller number is requested
        SecurePasswordGenerator.Generate(6).Length.Should().BeGreaterThanOrEqualTo(12);
        generated.Count.Should().Be(20, "CSPRNG passwords should be unique");
    }

    [Theory]
    [InlineData("admin@sims.local", true)]
    [InlineData("demo@localhost", true)]
    [InlineData("test@school.test", true)]
    [InlineData("bad@domain.invalid", true)]
    [InlineData("student@gmail.com", false)]
    [InlineData("lecturer@fpt.edu.vn", false)]
    public void MailKitSmtpEmailSender_IsDemoOrLocalDomain_ShouldProtectLocalDemoAddresses(string email, bool expected)
    {
        MailKitSmtpEmailSender.IsDemoOrLocalDomain(email).Should().Be(expected);
    }
}
