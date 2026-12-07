// SIMS.Tests.Unit/Services/StudentIdGeneratorTests.cs
// Unit tests verifying unified Student ID generation (SV + 4-digit year + sequential number) and zero collision guarantees.

using FluentAssertions;
using SIMS.Infrastructure.Services;

namespace SIMS.Tests.Unit.Services;

public class StudentIdGeneratorTests
{
    [Fact]
    public void GenerateNext_WhenEmpty_StartsAtSequence001ForGivenYear()
    {
        var id = StudentIdGenerator.GenerateNext([], 2026);
        id.Should().Be("SV2026001");
    }

    [Fact]
    public void GenerateNext_WithSeededIds_ReturnsNextSequentialIdWithoutCollision()
    {
        var existing = new[] { "SV2026001", "SV2026002", "SV2026003", "SV2026004", "SV2026005" };
        var next = StudentIdGenerator.GenerateNext(existing, 2026);
        next.Should().Be("SV2026006");
    }

    [Fact]
    public void GenerateNext_WithGapsAndUnorderedIds_PicksMaxPlusOneCaseInsensitively()
    {
        var existing = new[] { "sv2026010", "SV2026002", "SV2025999", "OTHER123" };
        var next = StudentIdGenerator.GenerateNext(existing, 2026);
        next.Should().Be("SV2026011");
    }

    [Fact]
    public void GenerateNext_WhenYearChanges_StartsFreshAt001ForNewYear()
    {
        var existing = new[] { "SV2026001", "SV2026005", "SV2026099" };
        var next = StudentIdGenerator.GenerateNext(existing, 2027);
        next.Should().Be("SV2027001");
    }

    [Fact]
    public void GenerateNext_Repeated100Times_Produces100UniqueIdsMatchingUnifiedFormat()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SV2026001", "SV2026002" };
        var generated = new List<string>();

        for (int i = 0; i < 100; i++)
        {
            var next = StudentIdGenerator.GenerateNext(ids, 2026);
            next.Should().MatchRegex(@"^SV2026\d{3,}$");
            ids.Add(next).Should().BeTrue("generator must never emit a duplicate ID");
            generated.Add(next);
        }

        generated.Should().HaveCount(100);
        generated.First().Should().Be("SV2026003");
        generated.Last().Should().Be("SV2026102");
    }
}
