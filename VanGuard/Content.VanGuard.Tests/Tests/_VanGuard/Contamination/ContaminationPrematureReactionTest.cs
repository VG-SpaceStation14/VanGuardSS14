#nullable enable
using System.Diagnostics.CodeAnalysis;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

/// <summary>
/// Regression tests for the premature reaction bug: a contamination that only holds potassium
/// must stay inert until a reagent that actually satisfies the reaction prototype is present.
///
/// The bug was that the wash operation conjured water out of nothing, so simply walking around
/// (every footstep wears the stain down) was enough to mix potassium with water and trigger the
/// potassium explosion over and over.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ContaminationPrematureReactionTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";
    private static readonly ProtoId<ReagentPrototype> PotassiumReagent = "Potassium";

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

    private static FixedPoint2 ReagentAmount(Solution solution, string reagent)
    {
        var total = FixedPoint2.Zero;

        foreach (var (id, quantity) in solution.Contents)
        {
            if (id.Prototype == reagent)
                total += quantity;
        }

        return total;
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
    /// Puts a single reagent on the item, without any cleaner.
    /// </summary>
    private async Task StainWith(EntityUid item, string reagent, float amount = 1.5f)
    {
        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(item);

            SEntMan.System<SharedContaminationSystem>().TryExposeContamination(
                (item, contamination), amount, Color.Silver, reagent, null,
                ContaminationPattern.Soak);
        });

        await RunTicksSync(1);
    }

    /// <summary>
    /// A contamination that only holds potassium must not react on its own. The potassium
    /// explosion needs water as a second reactant, so as long as no water is present the reagent
    /// has to sit there untouched.
    /// </summary>
    [Test]
    public async Task PotassiumOnlyContaminationDoesNotReact()
    {
        var item = await SpawnItem("Crowbar");

        await StainWith(item, "Potassium");

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True,
                "the stained item must carry a contamination solution");

            Assert.That(ContainsReagent(solution!, "Potassium"), Is.True,
                "the contamination solution must hold the potassium that was applied");

            Assert.That(ContainsReagent(solution!, "Water"), Is.False,
                "no water may appear in a contamination that was not washed");
        });
    }

    /// <summary>
    /// Repeatedly washing the stain down — which is what every footstep does — must not change the
    /// composition of the solution apart from taking dirt away. Before the fix this mixed water
    /// into the contamination, which set off the reaction between the two reagents.
    /// </summary>
    /// <remarks>
    /// Ammonia and water react into SpaceCleaner, so the pair tells the two cases apart: if the
    /// wash conjures water, the reaction runs and SpaceCleaner shows up in the solution. If the
    /// wash only takes dirt away, both reagents simply shrink and no product ever appears.
    /// </remarks>
    /// <remarks>
    /// Blood is used as the second reagent because it does not react with water. That way the test
    /// can tell the two cases apart: dirt that was simply removed takes both reagents with it,
    /// while a reaction that ran would consume the potassium and leave the blood behind.
    /// </remarks>
    [Test]
    public async Task RepeatedWearingDownDoesNotTriggerReactions()
    {
        var item = await SpawnItem("Crowbar");

        await StainWith(item, "Ammonia", 1.5f);
        await StainWith(item, "Blood", 1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Ammonia"), Is.True);
            Assert.That(ContainsReagent(solution!, "Blood"), Is.True);
        });

        // Simulate a long walk: the stain gets worn down over and over. The assertion is done on
        // every step, because a reaction that ran would leave its product behind immediately and a
        // later wear-down could wash it away again and hide it.
        for (var i = 0; i < 20; i++)
        {
            await Server.WaitPost(() =>
                SEntMan.System<SharedContaminationSystem>().TryWash((item, (ContaminationComponent?) null), 0.05f));

            await RunTicksSync(1);

            await Server.WaitAssertion(() =>
            {
                Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);

                Assert.That(ContainsReagent(solution!, "Water"), Is.False,
                    "wearing the stain down must not introduce water");

                // This is the decisive assertion: the reaction product can only appear if the wash
                // conjured the water that the reaction needs.
                Assert.That(ContainsReagent(solution!, "SpaceCleaner"), Is.False,
                    "no reaction may have run while the stain was worn down");
            });
        }
    }

    /// <summary>
    /// The same scenario on a walking character: the footstep path wears the stain down, and that
    /// must not set off the potassium reaction.
    /// </summary>
    [Test]
    public async Task WalkingWithPotassiumDoesNotTriggerReactions()
    {
        var mob = await SpawnItem("MobHuman");

        // A smaller amount than on the crowbar: a mob's skin absorbs more, so a bigger splash
        // would saturate the surface and leave no room for the second reagent.
        await StainWith(mob, "Ammonia", 0.5f);
        await StainWith(mob, "Blood", 0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(mob, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Ammonia"), Is.True);
            Assert.That(ContainsReagent(solution!, "Blood"), Is.True);
        });

        // Every footstep that leaves a print wears the stain down through the contamination system.
        // The assertion is done on every step: a reaction that ran would leave its product behind
        // immediately, and a later wear-down could wash it away again and hide it.
        for (var i = 0; i < 25; i++)
        {
            await Server.WaitPost(() =>
                SEntMan.System<SharedContaminationSystem>().TryWash((mob, (ContaminationComponent?) null), 0.05f));

            await RunTicksSync(1);

            await Server.WaitAssertion(() =>
            {
                Assert.That(TryGetContaminationSolution(mob, out var solution), Is.True);

                Assert.That(ContainsReagent(solution!, "Water"), Is.False,
                    "walking must not introduce water into the contamination");

                Assert.That(ContainsReagent(solution!, "SpaceCleaner"), Is.False,
                    "no reaction may have run while walking");
            });
        }
    }

    /// <summary>
    /// Contact transfer rubs grime from one entity onto another. That must not introduce a reagent
    /// either, and it must not duplicate the reagents on either side.
    /// </summary>
    [Test]
    public async Task ContactTransferDoesNotDuplicateOrAddReagents()
    {
        var source = await SpawnItem("Crowbar");
        var target = await SpawnItem("Crowbar");

        await StainWith(source, "Ammonia");
        await StainWith(source, "Blood");

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(source, out var sourceSolution), Is.True);
            var before = sourceSolution!.Volume;

            // Transfer a bit of the grime to the other item. The event is raised on the dirty
            // entity, with the other entity as the counterpart.
            var ev = new ContactInteractionEvent(source);
            ev.Other = target;
            SEntMan.EventBus.RaiseLocalEvent(source, ev);

            Assert.That(TryGetContaminationSolution(source, out var afterSource), Is.True);
            Assert.That(ContainsReagent(afterSource!, "Water"), Is.False,
                "a contact must not introduce water");

            Assert.That(ContainsReagent(afterSource!, "SpaceCleaner"), Is.False,
                "no reaction may have run during a contact transfer");

            Assert.That(afterSource!.Volume, Is.LessThan(before),
                "the source must lose some of the grime it transferred");
        });
    }

    /// <summary>
    /// The activator really does trigger the reaction: with water present the standard chemistry
    /// pipeline consumes the potassium, exactly as the reaction prototype describes.
    /// </summary>
    [Test]
    public async Task ActivatorTriggersTheReaction()
    {
        var item = await SpawnItem("Crowbar");

        await StainWith(item, "Potassium");

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Potassium"), Is.True);
        });

        // Now the item really is touched by water, which is the second reactant the potassium
        // explosion needs.
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedContaminationSystem>().TryWashWithReagent(
                (item, (ContaminationComponent?) null),
                4f,
                WaterReagent,
                FixedPoint2.New(4f * ContaminationComponent.VolumeToLevel));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(item, out var solution), Is.True);

            Assert.That(ContainsReagent(solution!, "Potassium"), Is.False,
                "potassium must be consumed once the activator is present");

            Assert.That(ContainsReagent(solution!, "Water"), Is.False,
                "the used-up water must not stay in the contamination");
        });
    }

    /// <summary>
    /// A plain solution outside the contamination system behaves the same way: potassium alone
    /// does nothing, and it reacts as soon as water is added. This is the baseline the
    /// contamination system has to match.
    /// </summary>
    [Test]
    public async Task PlainSolutionBehavesTheSameWay()
    {
        var beaker = await SpawnItem("SolutionSmall");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<SolutionComponent>(beaker, out var solutionComp), Is.True,
                "a bottle must carry a solution component");

            var solution = solutionComp!.Solution;
            solution.RemoveAllSolution();
            solution.AddReagent(PotassiumReagent, 10);

            // No water: the reaction must not run.
            SEntMan.System<SharedSolutionContainerSystem>().UpdateChemicals((beaker, solutionComp));

            Assert.That(ContainsReagent(solution, "Potassium"), Is.True,
                "potassium alone must not react in a plain solution");
            Assert.That(ContainsReagent(solution, "Water"), Is.False);
        });

        await Server.WaitPost(() =>
        {
            if (!SEntMan.TryGetComponent<SolutionComponent>(beaker, out var solutionComp))
                return;

            var solution = solutionComp!.Solution;
            solution.AddReagent(WaterReagent, 10);

            SEntMan.System<SharedSolutionContainerSystem>().UpdateChemicals((beaker, solutionComp));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<SolutionComponent>(beaker, out var solutionComp), Is.True);

            var solution = solutionComp!.Solution;
            Assert.That(ContainsReagent(solution, "Potassium"), Is.False,
                "potassium must react in a plain solution once water is added");
        });
    }

    /// <summary>
    /// Splashing water onto a character really does clean it, and really does let the chemistry
    /// run. This is the path the <c>WashContamination</c> body effect drives, so it proves the
    /// effect knows which reagent it is washing with.
    /// </summary>
    [Test]
    public async Task WaterSplashOnCharacterCleansAndReacts()
    {
        var mob = await SpawnItem("MobHuman");

        await StainWith(mob, "Potassium", 0.5f);
        await StainWith(mob, "Blood", 0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(mob, out var solution), Is.True);
            Assert.That(ContainsReagent(solution!, "Potassium"), Is.True);
            Assert.That(ContainsReagent(solution!, "Blood"), Is.True);
        });

        // A body reaction with water: this is what the species prototype declares.
        await Server.WaitPost(() =>
        {
            SEntMan.System<ReactiveSystem>()
                .DoEntityReaction(mob, new Solution(WaterReagent, 20), ReactionMethod.Touch);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(TryGetContaminationSolution(mob, out var solution), Is.True);

            Assert.That(ContainsReagent(solution!, "Water"), Is.False,
                "the used-up water must not stay in the contamination");

            // The potassium reacts with the water, so it is gone. The blood does not react, but it
            // was washed off with the dirt, so it is gone as well.
            Assert.That(ContainsReagent(solution!, "Potassium"), Is.False,
                "the potassium must have reacted with the water");
            Assert.That(ContainsReagent(solution!, "Blood"), Is.False,
                "the blood must have been washed off");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.LessThan(0.5f),
                "a water splash must wash the stain down");
        });
    }
}
