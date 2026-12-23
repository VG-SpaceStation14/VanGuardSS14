#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Research.Prototypes;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Research;

/// <summary>
/// Regression tests that scan every non-hidden <see cref="TechnologyPrototype"/> and
/// detect technology progression gaps: missing prerequisites, prereq chains that do
/// not reach a root, cross-discipline prereqs that would silently block independent
/// branches, and tier-2-or-above technologies that open without any prerequisite at
/// all. These are the failures that allow a player to research the middle or end of
/// a branch while skipping the start of the branch.
/// </summary>
[TestFixture]
public sealed class ResearchProgressionTest : GameTest
{
    private List<TechnologyPrototype> Techs()
    {
        return SProtoMan.EnumeratePrototypes<TechnologyPrototype>()
            .Where(t => !t.Hidden)
            .ToList();
    }

    [Test]
    public void EveryTierAtLeastTwoHasAPrerequisite()
    {
        var techs = Techs();
        // The hard "sequential progression" rule: a technology at tier >= 2 must be
        // gated by at least one explicit prerequisite inside the same branch. Without
        // this, the player can research the middle or the end of a branch while
        // skipping the start.
        var offenders = techs
            .Where(t => t.Tier >= 2 && t.TechnologyPrerequisites.Count == 0)
            .Select(t => $"{t.ID} [{t.Discipline}/tier={t.Tier}]")
            .ToList();

        Assert.That(offenders, Is.Empty,
            "Every tier-2+ technology must have at least one technologyPrerequisites " +
            "entry inside its discipline, otherwise the start of a branch can be skipped.\n" +
            "Offenders:\n  " + string.Join("\n  ", offenders));
    }

    [Test]
    public void EveryPrerequisiteIsInTheSameDiscipline()
    {
        var techs = Techs();
        var byId = techs.ToDictionary(t => t.ID);

        // Independent branches must stay independent. A prereq that points at another
        // discipline would silently block the target branch whenever the source branch
        // is locked out, or even when it is simply not researched.
        var cross = new List<string>();
        foreach (var tech in techs)
        {
            foreach (var prereq in tech.TechnologyPrerequisites)
            {
                if (!byId.TryGetValue(prereq, out var p))
                    continue;
                if (p.Discipline != tech.Discipline)
                    cross.Add($"{tech.ID} [{tech.Discipline}] depends on {p.ID} [{p.Discipline}]");
            }
        }

        Assert.That(cross, Is.Empty,
            "No technology should have a prerequisite from a different discipline - that would " +
            "silently block independent branches.\nOffenders:\n  " +
            string.Join("\n  ", cross));
    }

    [Test]
    public void EveryPrerequisiteChainReachesARoot()
    {
        var techs = Techs();
        var byId = techs.ToDictionary(t => t.ID);

        // For each tier-2+ technology, repeatedly expand its prerequisite list until
        // we hit a technology with no prerequisites. If any chain runs out of
        // prerequisites while still tier >= 2, there is a gap.
        var offenders = new List<string>();
        foreach (var tech in techs.Where(t => t.Tier >= 2))
        {
            var frontier = new Queue<string>();
            frontier.Enqueue(tech.ID);
            var seen = new HashSet<string>();
            var reachedRoot = false;

            while (frontier.TryDequeue(out var current))
            {
                if (!seen.Add(current))
                    continue;
                if (!byId.TryGetValue(current, out var node))
                {
                    offenders.Add($"{tech.ID}: prereq '{current}' is not a known technology");
                    reachedRoot = true; // Pretend root to stop here.
                    break;
                }

                if (node.TechnologyPrerequisites.Count == 0)
                {
                    // Reached a root. This branch is fine, move on.
                    reachedRoot = true;
                    break;
                }

                foreach (var p in node.TechnologyPrerequisites)
                    frontier.Enqueue(p);
            }

            if (!reachedRoot)
                offenders.Add($"{tech.ID}: prereq chain never reaches a tier-1 root technology");
        }

        Assert.That(offenders, Is.Empty,
            "Every technology's prereq chain must end at a tier-1 root. A chain that dies in " +
            "the middle means that branch is unreachable, while a chain that ends at a tier-2 " +
            "technology with no further prereqs means a mid-branch technology has no gate.\n" +
            "Offenders:\n  " + string.Join("\n  ", offenders));
    }

    [Test]
    public void TierOneRootsAlwaysHaveNoPrerequisite()
    {
        var techs = Techs();
        // Tier-1 technologies are the roots of each branch. By definition they must
        // not have prerequisites, otherwise the very start of a branch is locked behind
        // something earlier that does not exist.
        var offenders = techs
            .Where(t => t.Tier == 1 && t.TechnologyPrerequisites.Count > 0)
            .Select(t => $"{t.ID} [{t.Discipline}]")
            .ToList();

        Assert.That(offenders, Is.Empty,
            "Tier-1 technologies must be roots of their branch and have no prerequisites.\n" +
            "Offenders:\n  " + string.Join("\n  ", offenders));
    }

    [Test]
    public void CivilianMobilityHasAdvancedCleaningPrerequisite()
    {
        // Pin down the specific gap fixed in this PR: CivilianMobility (T2) used to
        // be reachable immediately, which in turn made QuantumFiberWeaving (T3)
        // reachable without studying any other tier-1 technology.
        var mobility = SProtoMan.Index<TechnologyPrototype>(new ProtoId<TechnologyPrototype>("CivilianMobility"));
        Assert.That(mobility.Tier, Is.GreaterThanOrEqualTo(2));
        Assert.That(mobility.TechnologyPrerequisites, Does.Contain("AdvancedCleaning"),
            "CivilianMobility must require AdvancedCleaning to be researched first");
    }
}
