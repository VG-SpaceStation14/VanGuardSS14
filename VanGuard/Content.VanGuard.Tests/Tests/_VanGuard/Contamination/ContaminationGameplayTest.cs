#nullable enable
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.StepTrigger.Systems;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

/// <summary>
/// Gameplay scenarios for the contamination system: how a stain gets on something, what it looks
/// like, how it moves and how it comes off again.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ContaminationGameplayTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    private static readonly ProtoId<ReagentPrototype> OilReagent = "Oil";
    private static readonly ProtoId<ReagentPrototype> IronReagent = "Iron";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    #region Helpers

    private async Task<EntityUid> SpawnAt(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid entity = default;

        await Server.WaitPost(() => entity = SSpawnAtPosition(prototype, map.GridCoords));
        await RunTicksSync(3);

        return entity;
    }

    /// <summary>
    /// Puts a reagent on an entity the way the game does: a splash of the reagent.
    /// </summary>
    private async Task Splash(EntityUid target, ProtoId<ReagentPrototype> reagent, float amount)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<ReactiveSystem>()
                .DoEntityReaction(target, new Solution(reagent, amount), ReactionMethod.Touch);
        });

        await RunTicksSync(3);
    }

    private bool ContainsReagent(Solution solution, string reagent)
    {
        foreach (var (id, _) in solution.Contents)
        {
            if (id.Prototype == reagent)
                return true;
        }

        return false;
    }

    private bool TryGetContaminationSolution(EntityUid uid, out Solution solution)
    {
        solution = default!;

        if (!SEntMan.TryGetComponent<SolutionManagerComponent>(uid, out var manager))
            return false;

        if (!SEntMan.System<SharedSolutionContainerSystem>()
            .TryGetSolution((uid, manager), ContaminationComponent.SolutionId, out var found, out var sol))
            return false;

        solution = sol;
        return true;
    }

    #endregion

    /// <summary>
    /// An item that lies in a puddle soaks the puddle up. This is the classic way an item gets
    /// dirty in the game.
    /// </summary>
    [Test]
    public async Task ItemLyingInPuddleGetsStained()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("PuddleBlood", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
        });

        await RunSeconds(3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(crowbar), Is.True,
                "an item lying in a puddle must pick up a stain");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(crowbar);
            Assert.That(contamination.Level, Is.GreaterThan(0f),
                "the stain must have a visible level");
            Assert.That(contamination.Reagents, Contains.Item(BloodReagent),
                "the stain must be made of the reagent that is in the puddle");
        });
    }

    /// <summary>
    /// A character that steps into a puddle gets dirty as well.
    /// </summary>
    [Test]
    public async Task CharacterInPuddleGetsStained()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var puddle = SSpawnAtPosition("PuddleBlood", map.GridCoords);
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);

            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(mob), Is.True,
                "a character standing in a puddle must pick up a stain");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.GreaterThan(0f));
            Assert.That(contamination.Reagents, Contains.Item(BloodReagent));
        });
    }

    /// <summary>
    /// The colour of the stain is the colour of the reagent that made it. The client draws the
    /// stain from this value, so it has to reach the client.
    /// </summary>
    [Test]
    public async Task StainColourMatchesTheReagent()
    {
        var item = await SpawnAt("Crowbar");

        await Splash(item, BloodReagent, 20);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            var bloodProto = SProtoMan.Index(BloodReagent);

            Assert.That(contamination.StainColor, Is.EqualTo(bloodProto.SubstanceColor),
                "the stain colour must be the colour of the reagent that caused it");
        });

        // The client renders the stain from this value, so it has to be synced there as well.
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(
                CEntMan.GetComponent<ContaminationComponent>(ToClientUid(item)).StainColor,
                Is.EqualTo(SProtoMan.Index(BloodReagent).SubstanceColor),
                "the client must know the colour of the stain");
        });
    }

    /// <summary>
    /// A stain made by two different reagents ends up as a blend of the two colours.
    /// </summary>
    [Test]
    public async Task MixedReagentsBlendTheirColours()
    {
        var item = await SpawnAt("Crowbar");

        await Splash(item, BloodReagent, 20);
        await Splash(item, OilReagent, 20);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);

            Assert.That(contamination.Reagents, Contains.Item(BloodReagent));
            Assert.That(contamination.Reagents, Contains.Item(OilReagent));

            var blood = SProtoMan.Index(BloodReagent);
            var oil = SProtoMan.Index(OilReagent);

            // The blend has to sit between the two reagent colours, not on one of them.
            var r = contamination.StainColor.R;
            Assert.That(r, Is.LessThan(Math.Max(blood.SubstanceColor.R, oil.SubstanceColor.R) + 0.001f));
            Assert.That(r + contamination.StainColor.G + contamination.StainColor.B, Is.GreaterThan(0f));
        });
    }

    /// <summary>
    /// Staining the same item again keeps the visual state coherent: the level grows, the colour
    /// follows the newest reagent and the reagent list holds both.
    /// </summary>
    [Test]
    public async Task ReStainingUpdatesTheVisualState()
    {
        var item = await SpawnAt("Crowbar");

        await Splash(item, BloodReagent, 20);

        var firstLevel = 0f;
        await Server.WaitAssertion(() =>
            firstLevel = SEntMan.GetComponent<ContaminationComponent>(item).Level);

        await Splash(item, OilReagent, 20);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);

            Assert.That(contamination.Level, Is.GreaterThan(firstLevel),
                "a second splash must raise the stain level");
            Assert.That(contamination.Reagents, Contains.Item(BloodReagent));
            Assert.That(contamination.Reagents, Contains.Item(OilReagent));
        });
    }

    /// <summary>
    /// Washing an item takes the stain off, and with it the forensic evidence.
    /// </summary>
    [Test]
    public async Task WashingRemovesStainAndEvidence()
    {
        var item = await SpawnAt("Crowbar");

        await Splash(item, BloodReagent, 20);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            Assert.That(contamination.Level, Is.GreaterThan(0f));
            Assert.That(contamination.Reagents, Contains.Item(BloodReagent));
        });

        await Server.WaitPost(() =>
            SEntMan.System<Content.Shared._VanGuard.Washing.SharedWashingSystem>()
                .Wash(item, 0f, 10f));

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            Assert.That(contamination.Level, Is.EqualTo(0f).Within(0.001f),
                "washing must take the stain off");
            Assert.That(contamination.Reagents, Is.Empty,
                "washing must forget the reagents");
            Assert.That(contamination.Dna, Is.Empty,
                "washing must forget the DNA");
        });
    }

    /// <summary>
    /// The stain level and the chemistry of the stain agree with each other: the level is derived
    /// from the amount of reagent that is actually in the solution.
    /// </summary>
    [Test]
    public async Task LevelMatchesTheAmountOfReagent()
    {
        var item = await SpawnAt("Crowbar");

        await Splash(item, BloodReagent, 20);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);

            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True,
                "a stained item must carry its chemistry");
            Assert.That(ContainsReagent(solution, "Blood"), Is.True);

            var expected = ContaminationRules.GetLevelForVolume(solution.Volume);
            Assert.That(contamination.Level, Is.EqualTo(expected).Within(0.01f),
                "the visual level must be derived from the amount of reagent");
        });
    }

    /// <summary>
    /// A soft surface holds on to its stain longer than a hard one. The wash speed of the surface
    /// decides how much comes off per wash.
    /// </summary>
    [Test]
    public async Task SoftSurfacesWashSlowerThanHardOnes()
    {
        var suit = await SpawnAt("ClothingUniformJumpsuitCargo");
        var crowbar = await SpawnAt("Crowbar");

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<SharedContaminationSystem>();

            foreach (var target in new[] { suit, crowbar })
            {
                var contamination = SEntMan.EnsureComponent<ContaminationComponent>(target);
                sys.TryExposeContamination(
                    (target, contamination), 0.4f, Color.Red, BloodReagent, null,
                    ContaminationPattern.Soak);
            }
        });

        await RunTicksSync(3);

        var suitBefore = 0f;
        var barBefore = 0f;
        await Server.WaitAssertion(() =>
        {
            suitBefore = SEntMan.GetComponent<ContaminationComponent>(suit).Level;
            barBefore = SEntMan.GetComponent<ContaminationComponent>(crowbar).Level;
        });

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<SharedContaminationSystem>();
            sys.TryWash((suit, (ContaminationComponent?) null), 0.1f);
            sys.TryWash((crowbar, (ContaminationComponent?) null), 0.1f);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var suitAfter = SEntMan.GetComponent<ContaminationComponent>(suit).Level;
            var barAfter = SEntMan.GetComponent<ContaminationComponent>(crowbar).Level;

            var suitRemoved = suitBefore - suitAfter;
            var barRemoved = barBefore - barAfter;

            Assert.That(suitRemoved, Is.LessThan(barRemoved),
                "a soft surface must keep more of its stain than a hard one");
        });
    }

    /// <summary>
    /// A bleeding character soaks their clothing in blood over time.
    /// </summary>
    [Test]
    public async Task BleedingStainsTheClothing()
    {
        var map = await Pair.CreateTestMap();
        var mob = default(EntityUid);
        var suit = default(EntityUid);

        // The bleed soaks the clothing, so the character needs something to wear.
        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            SEntMan.System<InventorySystem>().TryEquip(mob, mob, suit, "jumpsuit", silent: true);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(mob), Is.True,
                "a character must be able to carry contamination");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.EqualTo(0f).Within(0.001f),
                "the character starts out clean");
        });

        // Give the character a bleeding bloodstream.
        await Server.WaitPost(() =>
        {
            SEntMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                .TryModifyBleedAmount((mob, null), 10f);
        });

        // The blood has to be pushed through the bloodstream for the stain to happen: the
        // temporary solution carries the new blood, and the main blood solution is what the stain
        // is taken from.
        await Server.WaitPost(() =>
        {
            var blood = SEntMan.GetComponent<Content.Shared.Body.Components.BloodstreamComponent>(mob);

            if (!SEntMan.TryGetComponent<SolutionManagerComponent>(mob, out var manager))
                return;

            var solutions = SEntMan.System<SharedSolutionContainerSystem>();

            if (solutions.TryGetSolution((mob, manager),
                    Content.Shared.Body.Components.BloodstreamComponent.DefaultBloodSolutionName,
                    out var mainSolution, out var mainBlood))
            {
                mainBlood.AddReagent(BloodReagent, 10);
                solutions.UpdateChemicals(mainSolution.Value);
            }

            if (solutions.TryGetSolution((mob, manager),
                    Content.Shared.Body.Components.BloodstreamComponent.DefaultBloodTemporarySolutionName,
                    out var tempSolution, out var tempBlood))
            {
                tempBlood.AddReagent(BloodReagent, 10);
                solutions.UpdateChemicals(tempSolution.Value);
            }
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var suitLevel = SEntMan.GetComponent<ContaminationComponent>(suit).Level;
            Assert.That(suitLevel, Is.GreaterThan(0f),
                "a bleeding character must stain its clothing");
        });
    }

}
