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
/// detect technology progression gaps: missing prerequisite references, prereq
/// chains that loop forever, cross-discipline prereqs that would silently block
/// independent branches, and a specific regression where a tier-2 technology in the
/// CivilianServices branch could be researched for free and then unlock a tier-3
/// technology. The new build chose explicit per-prototype prerequisites instead of
/// the old build's tier-based server gating; the tests below verify the data is
/// consistent with that choice, not that every tier-2+ must have a prerequisite.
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

        // For every technology that does have prerequisites, the prereq chain must
        // terminate at a technology with no prerequisites. If the chain loops or
        // references a missing prototype, this fails.
        var offenders = new List<string>();
        foreach (var tech in techs.Where(t => t.TechnologyPrerequisites.Count > 0))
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
                offenders.Add($"{tech.ID}: prereq chain never reaches a root technology");
        }

        Assert.That(offenders, Is.Empty,
            "Every technology's prereq chain must end at a root technology (no prerequisites).\n" +
            "Offenders:\n  " + string.Join("\n  ", offenders));
    }

    [Test]
    public void CivilianMobilityHasAtLeastOnePrerequisite()
    {
        // Pin down the specific regression: CivilianMobility (T2 in CivilianServices)
        // used to have no technologyPrerequisites, so it could be researched for free
        // and immediately unlock QuantumFiberWeaving (T3) through its already-correct
        // prereq on CivilianMobility. The fix made CivilianMobility depend on
        // AdvancedCleaning; this test only asserts that it has a prereq at all, so the
        // exact prereq can be re-tuned later without changing the test.
        var mobility = SProtoMan.Index<TechnologyPrototype>(new ProtoId<TechnologyPrototype>("CivilianMobility"));
        Assert.That(mobility.Tier, Is.GreaterThanOrEqualTo(2));
        Assert.That(mobility.TechnologyPrerequisites, Is.Not.Empty,
            "CivilianMobility must require at least one tier-1 technology in the same branch " +
            "so that QuantumFiberWeaving (T3, depends on CivilianMobility) cannot be researched " +
            "without studying any other tier-1 technology.");
    }
}
