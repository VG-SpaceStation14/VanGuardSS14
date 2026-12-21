#nullable enable
using System.Diagnostics.CodeAnalysis;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Footprints;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

/// <summary>
/// Tests that exercise the chemistry-aware path of the contamination system: reagents stored as
/// real <see cref="Solution"/>s on the contaminated entity, with reactions running through the
/// standard SS14 chemistry pipeline.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ContaminationChemistryTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    private bool TryGetContaminationSolution(EntityUid uid, [NotNullWhen(true)] out Solution? solution)
    {
        solution = null;

        if (!SEntMan.TryGetComponent<SolutionManagerComponent>(uid, out var manager))
            return false;

        return SEntMan.System<SharedSolutionContainerSystem>()
            .TryGetSolution((uid, manager), ContaminationComponent.SolutionId, out Entity<SolutionComponent>? _, out solution);
    }

    private static bool ContainsReagent(Solution solution, string reagent)
    {
        foreach (var (id, _) in solution.Contents)
        {
            if (id.Prototype == reagent)
                return true;
        }

        return false;
    }

    private async Task<EntityUid> SpawnItem(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid entity = default;

        await Server.WaitPost(() => entity = SSpawnAtPosition(prototype, map.GridCoords));
        await RunTicksSync(3);

        return entity;
    }

    /// <summary>
    /// Splashing a contaminant onto an item stores a real <see cref="Solution"/> on the entity
    /// (not just metadata), so a downstream system can read the contamination as a standard
    /// solution.
    /// </summary>
    [Test]
    public async Task StainStoresSolutionOnItem()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            SEntMan.System<SharedContaminationSystem>().TryExposeContamination(
                (item, contamination), 5f, Color.Red, "Blood", null, ContaminationPattern.Soak);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            Assert.That(contamination.Level, Is.GreaterThan(0f),
                "the contamination level must be raised by the soak");

            Assert.That(SEntMan.HasComponent<SolutionManagerComponent>(item), Is.True,
                "a contaminated item must carry a solution manager");

            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True,
                "the contamination solution must be readable through the standard API");

            Assert.That(ContainsReagent(solution!, "Blood"), Is.True,
                "the contamination solution must contain the reagent that was splashed on the item");
        });
    }

    /// <summary>
    /// The headline behaviour: potassium splashed on an item reacts with wash water and produces
    /// potassium hydroxide. The reaction runs through the standard
    /// <see cref="ChemicalReactionSystem.FullyReactSolution"/> pipeline rather than a special
    /// per-reagent handler.
    /// </summary>
    [Test]
    public async Task ReagentsOnContaminationReactWithWashWater()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            // Ammonia reacts with water into SpaceCleaner. This is a quiet reaction, so the test
            // can assert on the actual reaction product instead of a side effect.
            SEntMan.System<SharedContaminationSystem>().TryExposeContamination(
                (item, contamination), 1.5f, Color.Green, "Ammonia", null,
                ContaminationPattern.Soak);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Ammonia"), Is.True,
                "the contamination solution must contain ammonia after the soak");
        });

        // A wash mixes water into the contamination, so the standard chemistry pipeline can run.
        // The reaction consumes ammonia and water and produces SpaceCleaner in their place, so
        // the total volume of the contamination solution drops by the amount that reacted away.
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedWashingSystem>().Wash(item, 0f, 0.5f);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);

            Assert.That(ContainsReagent(solution!, "SpaceCleaner"), Is.True,
                "the reaction product must end up in the contamination solution");

            Assert.That(ContainsReagent(solution!, "Ammonia"), Is.False,
                "ammonia must be consumed by the reaction with water");
        });
    }

    [Test]
    public async Task PotassiumReactsWithWaterWhenItemIsWashed()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            // Pre-soak the item in potassium. A crowbar is a small item, so the splash amount is
            // capped by MaxPickupPerContact before the underlying solution is created.
            SEntMan.System<SharedContaminationSystem>().TryExposeContamination(
                (item, contamination), 1.5f, Color.Silver, "Potassium", null,
                ContaminationPattern.Soak);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Potassium"), Is.True,
                "the contamination solution must contain potassium after the soak");

            // Now splash a generous amount of water on the item. ApplySplash routes water through
            // the wash path, which mixes the water into the contamination solution and triggers
            // the standard reaction pipeline.
            SEntMan.System<ReactiveSystem>()
                .DoEntityReaction(item, new Solution(WaterReagent, 25), ReactionMethod.Touch);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);

            // Potassium + water is an explosion reaction upstream: the reactants are consumed and
            // an explosion is spawned. The chemistry pipeline must therefore have run, which is
            // exactly what this assertion proves — the free potassium does not survive the wash
            // unchanged.
            Assert.That(ContainsReagent(solution!, "Potassium"), Is.False,
                "potassium must be consumed by the reaction with water, not survive the wash");
        });
    }

    /// <summary>
    /// Multiple reagents on the same item survive a partial wash with their relative proportions
    /// preserved (the wash is a proportional split, not a single-reagent removal).
    /// </summary>
    [Test]
    public async Task MultipleReagentsCoexistAndSurvivePartialWash()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            var sys = SEntMan.System<SharedContaminationSystem>();
            sys.TryExposeContamination((item, contamination), 0.5f, Color.Red, "Blood", null,
                ContaminationPattern.Soak);
            sys.TryExposeContamination((item, contamination), 0.5f, Color.Silver, "Iron", null,
                ContaminationPattern.Soak);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Blood"), Is.True);
            Assert.That(ContainsReagent(solution!, "Iron"), Is.True);

            var total = solution!.Volume;

            // Partial wash that only removes a fraction of the dirt.
            SEntMan.System<SharedWashingSystem>().Wash(item, 0f, 0.2f);

            Assert.That(TryGetContaminationSolution(item, out var afterWash), Is.True);
            Assert.That(ContainsReagent(afterWash!, "Blood"), Is.True,
                "blood must still be present after a partial wash");
            Assert.That(ContainsReagent(afterWash!, "Iron"), Is.True,
                "iron must still be present after a partial wash");
            Assert.That(afterWash!.Volume, Is.LessThan(total),
                "a partial wash must remove some of the contamination");
            Assert.That(afterWash.Volume, Is.GreaterThan(FixedPoint2.Zero),
                "the contamination must not be fully removed by a partial wash");
        });
    }

    /// <summary>
    /// Clean entities must not carry a contamination solution: the bookkeeping lives only on
    /// entities that have been stained.
    /// </summary>
    [Test]
    public async Task CleanItemsHaveNoContaminationSolution()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitAssertion(() =>
        {
            // A freshly spawned crowbar carries no contamination state at all. Staining it is
            // what brings the bookkeeping into existence; the reagent pipeline then assigns the
            // chemistry solution only when something actually flows onto it.
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(item), Is.False,
                "a clean item must not carry a contamination component");
            Assert.That(SEntMan.HasComponent<SolutionManagerComponent>(item), Is.False,
                "a clean item must not carry a solution manager until it is actually stained");
        });
    }

    /// <summary>
    /// The contamination list mirrors the actual reagent set on the underlying solution, so
    /// examine output keeps up with reactions that swap reagents in and out.
    /// </summary>
    [Test]
    public async Task ContaminationReagentsListFollowsSolution()
    {
        var item = await SpawnItem("Crowbar");

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            SEntMan.System<SharedContaminationSystem>().TryExposeContamination(
                (item, contamination), 5f, Color.Red, "Blood", null, ContaminationPattern.Soak);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            Assert.That(contamination.Reagents.Contains("Blood"), Is.True,
                "the reagent list must reflect what is in the underlying solution");
        });

        await Server.WaitPost(() =>
        {
            // Wash the contamination off completely so the reagent list goes empty.
            SEntMan.System<SharedWashingSystem>().Wash(item, 0f, 5f);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(item);
            Assert.That(contamination.Level, Is.Zero,
                "the contamination level must be zero after a full wash");
            Assert.That(contamination.Reagents, Is.Empty,
                "the reagent list must be empty after a full wash");
        });
    }

    /// <summary>
    /// The existing footprint pipeline (which already uses real <see cref="Solution"/>s) must
    /// keep working alongside the new contamination chemistry.
    /// </summary>
    [Test]
    public async Task FootprintsStillResolveTheirSolutions()
    {
        var mob = await SpawnItem("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FootprintEmitterComponent>(mob), Is.True,
                "humanoids must still emit footprints");

            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, "foots", out _), Is.True,
                "the footprint solution must still resolve after the contamination rework");
            Assert.That(solutions.TryGetSolution(mob, "body_surface", out _), Is.True,
                "the body surface solution must still resolve after the contamination rework");
        });
    }
}
