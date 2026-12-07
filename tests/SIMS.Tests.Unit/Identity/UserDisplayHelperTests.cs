// SIMS.Tests.Unit/Identity/UserDisplayHelperTests.cs
// Unit tests for avatar initials, display name resolution, and role-placeholder guards.

using FluentAssertions;
using SIMS.Infrastructure.Identity;

namespace SIMS.Tests.Unit.Identity;

public class UserDisplayHelperTests
{
    [Theory]
    [InlineData("Nguyen Minh Anh", "NA")]
    [InlineData("Nguyễn Minh Khôi", "NK")]
    [InlineData("Trần Quang Minh", "TM")]
    [InlineData("System Administrator", "SA")]
    [InlineData("  Tran   Quoc   Bao  ", "TB")]
    [InlineData("Alice", "AL")]
    [InlineData("Z", "Z")]
    [InlineData("", "U")]
    [InlineData("   ", "U")]
    public void GetInitials_ShouldExtractFirstAndLastWordInitials(string name, string expected)
    {
        UserDisplayHelper.GetInitials(name).Should().Be(expected);
    }

    [Theory]
    [InlineData("Nguyen Minh Anh", "student@sims.local", "Nguyen Minh Anh")]
    [InlineData("System Administrator", "admin@sims.local", "System Administrator")]
    [InlineData("", "minh.anh@sims.local", "Minh.anh")]
    [InlineData("   ", "quocbao@sims.local", "Quocbao")]
    [InlineData("Student", "linh.nguyen@sims.local", "Linh.nguyen")]
    [InlineData("Teacher", "bao.tran@sims.local", "Bao.tran")]
    [InlineData("Admin", "ops.lead@sims.local", "Ops.lead")]
    [InlineData("Sinh viên", "hoa.le@sims.local", "Hoa.le")]
    [InlineData(null, "khang@sims.local", "Khang")]
    [InlineData(null, null, "User")]
    public void ResolveDisplayName_ShouldNeverReturnRolePlaceholder_AndFallBackToCapitalizedEmailPrefix(
        string? fullName,
        string? email,
        string expected)
    {
        UserDisplayHelper.ResolveDisplayName(fullName, email).Should().Be(expected);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("Student", true)]
    [InlineData("teacher", true)]
    [InlineData("ADMIN", true)]
    [InlineData("Quản trị", true)]
    [InlineData("Giảng viên", true)]
    [InlineData("Sinh viên", true)]
    [InlineData("System Administrator", false)]
    [InlineData("Nguyen Minh Anh", false)]
    public void IsRolePlaceholder_ShouldDetectEmptyAndRoleNamesOnly(string? value, bool expected)
    {
        UserDisplayHelper.IsRolePlaceholder(value).Should().Be(expected);
    }
}
