using BimContour.Revit.Mcp.Core.Skills;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     Hot reload leaves every earlier build of a module in the application domain, so the skill
///     catalog must keep the newest build of a module and exactly one skill per id.
/// </summary>
public sealed class McpSkillSelectionTests
{
    [Test]
    public async Task NewestPerModule_KeepsTheHighestVersionOfEachModule()
    {
        var candidates = new[]
        {
            new Candidate("Tep", new Version(0, 0, 0, 671)),
            new Candidate("Tep", new Version(0, 0, 0, 672)),
            new Candidate("Cutoff", new Version(0, 0, 0, 671))
        };

        var newest = McpSkillSelection.NewestPerModule(
            candidates,
            candidate => candidate.Key,
            candidate => candidate.Version);

        await Assert.That(newest.Count).IsEqualTo(2);
        await Assert.That(newest.Single(candidate => candidate.Key == "Tep").Version)
            .IsEqualTo(new Version(0, 0, 0, 672));
        await Assert.That(newest.Single(candidate => candidate.Key == "Cutoff").Version)
            .IsEqualTo(new Version(0, 0, 0, 671));
    }

    [Test]
    public async Task NewestPerModule_KeepsTheFirstCandidateOnEqualVersions()
    {
        var first = new Candidate("Tep", new Version(0, 0, 0, 672));
        var second = new Candidate("Tep", new Version(0, 0, 0, 672));

        var newest = McpSkillSelection.NewestPerModule(
            new[] { first, second },
            candidate => candidate.Key,
            candidate => candidate.Version);

        await Assert.That(newest.Count).IsEqualTo(1);
        await Assert.That(ReferenceEquals(newest[0], first)).IsTrue();
    }

    [Test]
    public async Task FirstPerId_KeepsTheFirstSkillOfEveryId()
    {
        var candidates = new[]
        {
            new Candidate("tep.calculate", new Version(0, 0, 0, 672)),
            new Candidate("tep.calculate", new Version(0, 0, 0, 671)),
            new Candidate("cutoff.build", new Version(0, 0, 0, 672))
        };

        var unique = McpSkillSelection.FirstPerId(candidates, candidate => candidate.Key);

        await Assert.That(unique.Count).IsEqualTo(2);
        await Assert.That(unique[0].Version).IsEqualTo(new Version(0, 0, 0, 672));
    }

    [Test]
    public async Task EmptyInput_YieldsNoItems()
    {
        var newest = McpSkillSelection.NewestPerModule(
            Array.Empty<Candidate>(),
            candidate => candidate.Key,
            candidate => candidate.Version);
        var unique = McpSkillSelection.FirstPerId(Array.Empty<Candidate>(), candidate => candidate.Key);

        await Assert.That(newest.Count).IsEqualTo(0);
        await Assert.That(unique.Count).IsEqualTo(0);
    }

    private sealed record Candidate(string Key, Version Version);
}
