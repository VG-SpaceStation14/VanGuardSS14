using Content.Shared._VanGuard.Contamination;
using NUnit.Framework;

namespace Content.Tests.Shared._VanGuard.Contamination;

[TestFixture]
[TestOf(typeof(ContaminationRules))]
public sealed class ContaminationRulesTest
{
    [Test]
    public void PhaseFollowsAccumulationThresholds()
    {
        Assert.That(ContaminationRules.GetPhase(0f), Is.EqualTo(ContaminationPhase.Clean));
        Assert.That(ContaminationRules.GetPhase(ContaminationRules.SpottedThreshold), Is.EqualTo(ContaminationPhase.Spotted));
        Assert.That(ContaminationRules.GetPhase(ContaminationRules.PatchedThreshold - 0.001f), Is.EqualTo(ContaminationPhase.Spotted));
        Assert.That(ContaminationRules.GetPhase(ContaminationRules.PatchedThreshold), Is.EqualTo(ContaminationPhase.Patched));
        Assert.That(ContaminationRules.GetPhase(ContaminationRules.HeavyThreshold), Is.EqualTo(ContaminationPhase.Heavy));
        Assert.That(ContaminationRules.GetPhase(ContaminationRules.CoveredThreshold), Is.EqualTo(ContaminationPhase.Covered));
        Assert.That(ContaminationRules.GetPhase(1f), Is.EqualTo(ContaminationPhase.Covered));
    }

    [Test]
    public void PorousSurfacesAbsorbMoreAndRinseSlower()
    {
        var soft = ContaminationRules.GetProfile(ContaminationSurfaceKind.Soft);
        var hard = ContaminationRules.GetProfile(ContaminationSurfaceKind.Hard);
        var glass = ContaminationRules.GetProfile(ContaminationSurfaceKind.Glass);

        Assert.That(soft.Absorption, Is.GreaterThan(hard.Absorption));
        Assert.That(hard.WashSpeed, Is.GreaterThanOrEqualTo(soft.WashSpeed));
        Assert.That(glass.WashSpeed, Is.GreaterThan(hard.WashSpeed));
    }

    [Test]
    public void LargerItemsGetLessCoverageFromTheSameAmount()
    {
        Assert.That(ContaminationRules.GetItemSizeFactor(1), Is.GreaterThan(ContaminationRules.GetItemSizeFactor(2)));
        Assert.That(ContaminationRules.GetItemSizeFactor(2), Is.GreaterThan(ContaminationRules.GetItemSizeFactor(4)));
        Assert.That(ContaminationRules.GetItemSizeFactor(4), Is.GreaterThan(ContaminationRules.GetItemSizeFactor(16)));
    }
}
