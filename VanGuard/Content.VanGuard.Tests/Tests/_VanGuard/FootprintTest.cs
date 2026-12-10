using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Maths;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Standing;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;

namespace Content.IntegrationTests.Tests._VanGuard;

[TestFixture]
public sealed class FootprintTest : GameTest
{
    [Test]
    public async Task DryWalkingLeavesNoFootprints()
    {
        var (_, mob) = await PrepareWalker();
        await Move(mob);

        Assert.That(await CountFootprints(), Is.Zero, "A dry walker must not leave footprints");
    }

    [Test]
    public async Task CarrierLiquidIsConsumedAndFootprintsStop()
    {
        var (solutions, mob) = await PrepareWalker();
        var foots = GetFoots(solutions, mob);

        await Server.WaitPost(() => solutions.ForceAddSolution(foots, new Solution("Blood", 2)));

        await Move(mob);
        var firstCount = await CountFootprints();
        Assert.That(firstCount, Is.GreaterThan(0), "A wet walker should leave footprints");

        var printHasBlood = false;
        await Server.WaitAssertion(() =>
        {
            var prints = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            while (prints.MoveNext(out var uid, out var print))
            {
                if (!solutions.TryGetSolution(uid, print.ContainerName, out _, out var printSolution))
                    continue;

                if (printSolution.Contents.Any(reagent => reagent.Reagent.Prototype == "Blood"))
                    printHasBlood = true;
            }
        });

        Assert.That(printHasBlood, Is.True, "Footprint should carry the reagent transferred from the walker");
        var remaining = await GetVolume(solutions, foots);
        Assert.That(remaining, Is.LessThan(2f), "Walking should consume the carried liquid");

        await Server.WaitPost(() =>
        {
            foots.Comp.Solution.RemoveAllSolution();
            var existing = new List<EntityUid>();
            var query = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            while (query.MoveNext(out var uid, out _))
                existing.Add(uid);

            foreach (var uid in existing)
                SEntMan.DeleteEntity(uid);
        });

        var emptyCount = await CountFootprints();
        await Move(mob);
        Assert.That(await CountFootprints(), Is.EqualTo(emptyCount), "No new footprints should appear after the carrier is empty");

        await Server.WaitPost(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(mob);
            xform.LocalPosition = Vector2.Zero;
            SEntMan.GetComponent<FootprintEmitterComponent>(mob).LastStepPosition = Vector2.Zero;
            solutions.ForceAddSolution(foots, new Solution("Blood", 1));
        });

        Assert.That(await GetVolume(solutions, foots), Is.GreaterThan(0f), "Carrier should be refilled");
        await Move(mob);
        Assert.That(await CountFootprints(), Is.GreaterThan(emptyCount), "Stepping in liquid again should enable footprints");
    }

    [Test]
    public async Task PuddleContactTransfersLiquidToWalker()
    {
        var (solutions, mob) = await PrepareWalker();
        var foots = GetFoots(solutions, mob);

        EntityUid puddle = default;
        await Server.WaitPost(() =>
        {
            puddle = SEntMan.SpawnAtPosition("PuddleBloodSmall", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var ev = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref ev);
        });

        Assert.That(await GetVolume(solutions, foots), Is.GreaterThan(0f),
            "Stepping into a reagent puddle should transfer liquid to the walker immediately");
    }


    [Test]
    public async Task TakingShoesOffDropsTheCarriedLiquid()
    {
        var (solutions, mob) = await PrepareWalker();
        var foots = GetFoots(solutions, mob);

        EntityUid shoes = default;
        await Server.WaitPost(() =>
        {
            shoes = SEntMan.SpawnAtPosition("ClothingShoesColorBlack", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            var puddle = SEntMan.SpawnAtPosition("PuddleBloodSmall", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var ev = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref ev);
        });

        Assert.That(await GetVolume(solutions, foots), Is.GreaterThan(0f),
            "walking into the puddle in boots should fill the carrier");

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(mob, mob, "shoes", silent: true), Is.True);
        });

        // The liquid belonged to the boots: the carrier is dropped and clean bare feet leave nothing.
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetVolumeSync(solutions, foots), Is.Zero,
                "taking the boots off must drop the liquid they picked up");
        });
    }

    [Test]
    public async Task CrawlingLeavesAContinuousDragMark()
    {
        var (solutions, mob) = await PrepareWalker();
        var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(mob);
        Assert.That(solutions.ResolveSolution(mob, emitter.BodySurfaceSolutionName,
            ref emitter.BodySurfaceSolution, out _), Is.True);
        var body = emitter.BodySurfaceSolution!.Value;

        await Server.WaitPost(() => solutions.ForceAddSolution(body, new Solution("JuiceBanana", 4)));

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().Down(mob, force: true), Is.True);
        });

        await Move(mob);

        var drags = 0;
        await Server.WaitAssertion(() =>
        {
            var prints = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            while (prints.MoveNext(out _, out var print))
            {
                if (print.PrintType == PrintType.DragMark)
                    drags++;
            }
        });

        Assert.That(drags, Is.GreaterThan(1), "crawling must leave a trail of drag marks");
    }

    [Test]
    public async Task JuiceFootprintsKeepTheJuiceColour()
    {
        var (solutions, mob) = await PrepareWalker();
        var foots = GetFoots(solutions, mob);

        await Server.WaitPost(() => solutions.ForceAddSolution(foots, new Solution("JuiceBanana", 2)));
        await Move(mob);

        await Server.WaitAssertion(() =>
        {
            var appearance = SEntMan.System<SharedAppearanceSystem>();

            var prints = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            var checkedPrint = false;

            while (prints.MoveNext(out var uid, out _))
            {
                if (!appearance.TryGetData(uid, FootprintVisualParameter.TrackColor, out Color color))
                    continue;

                checkedPrint = true;
                Assert.That(color.G, Is.GreaterThan(0.8f),
                    "a juice footprint must stay yellow-ish instead of turning red");
                Assert.That(color.B, Is.GreaterThan(0.3f));
                break;
            }

            Assert.That(checkedPrint, Is.True, "a tracked juice footprint must exist");
        });
    }

    [Test]
    public async Task CleaningFootprintRecomputesTrackColor()
    {
        var (solutions, mob) = await PrepareWalker();
        var foots = GetFoots(solutions, mob);
        await Server.WaitPost(() => solutions.ForceAddSolution(foots, new Solution("Blood", 2)));

        await Move(mob);

        EntityUid print = default;
        Color initialColor = default;
        await Server.WaitAssertion(() =>
        {
            var prints = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            while (prints.MoveNext(out var uid, out var component))
            {
                if (!solutions.TryGetSolution(uid, component.ContainerName, out _, out var printSolution))
                    continue;

                if (!printSolution.Contents.Any(reagent => reagent.Reagent.Prototype == "Blood"))
                    continue;

                print = uid;
                SentManAppearance().TryGetData(uid, FootprintVisualParameter.TrackColor, out initialColor);
            }
        });

        Assert.That(print, Is.Not.EqualTo(default(EntityUid)), "Expected a blood footprint");

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<FootprintComponent>(print);
            Assert.That(solutions.ResolveSolution(print, component.ContainerName, ref component.SolutionContainer, out _), Is.True);
            solutions.RemoveReagent(component.SolutionContainer!.Value, "Blood", FixedPoint2.New(0.25));
        });
        await Server.WaitIdleAsync();

        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<FootprintComponent>(print);
            Assert.That(solutions.ResolveSolution(print, component.ContainerName, ref component.SolutionContainer, out var solution), Is.True);
            Assert.That(SentManAppearance().TryGetData(print, FootprintVisualParameter.TrackColor, out Color partial), Is.True);
            Assert.That(partial, Is.EqualTo(SEntMan.System<SharedPuddleSystem>().GetSolutionColor(solution)));
        });

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<FootprintComponent>(print);
            Assert.That(solutions.ResolveSolution(print, component.ContainerName, ref component.SolutionContainer, out _), Is.True);
            solutions.RemoveAllSolution(component.SolutionContainer!.Value);
            solutions.AddSolution(component.SolutionContainer!.Value, new Solution("Water", 0.5));
        });
        await Server.WaitIdleAsync();

        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<FootprintComponent>(print);
            Assert.That(solutions.ResolveSolution(print, component.ContainerName, ref component.SolutionContainer, out var solution), Is.True);

            Assert.That(SentManAppearance().TryGetData(print, FootprintVisualParameter.TrackColor, out Color updated), Is.True);
            Assert.That(updated, Is.Not.EqualTo(initialColor));
            Assert.That(updated, Is.EqualTo(SEntMan.System<SharedPuddleSystem>().GetSolutionColor(solution)));
        });
    }

    private AppearanceSystem SentManAppearance()
    {
        return SEntMan.System<AppearanceSystem>();
    }

    private async Task<(SharedSolutionContainerSystem Solutions, EntityUid Mob)> PrepareWalker()
    {
        var map = await Pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, Vector2.Zero);
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var gravity = SEntMan.TryGetComponent<GravityComponent>(map.Grid, out var existing)
                ? existing
                : SEntMan.AddComponent<GravityComponent>(map.Grid);
            gravity!.Enabled = true;

            mob = SEntMan.SpawnAtPosition("MobHuman", coords);
        });

        await Server.WaitAssertion(() =>
        {
            var input = SEntMan.GetComponent<InputMoverComponent>(mob);
            input.HeldMoveButtons = MoveButtons.Right;
        });

        return (SEntMan.System<SharedSolutionContainerSystem>(), mob);
    }

    private async Task Move(EntityUid mob, MoveButtons direction = MoveButtons.Right)
    {
        await Server.WaitPost(() =>
        {
            var input = SEntMan.GetComponent<InputMoverComponent>(mob);
            input.HeldMoveButtons = direction;
        });

        await RunSeconds(1.5f);
    }

    private Entity<SolutionComponent> GetFoots(SharedSolutionContainerSystem solutions, EntityUid mob)
    {
        var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(mob);
        Assert.That(solutions.ResolveSolution(mob, emitter.FootsSolutionName, ref emitter.FootsSolution, out var foots), Is.True);
        return emitter.FootsSolution!.Value;
    }

    private float GetVolumeSync(SharedSolutionContainerSystem solutions, Entity<SolutionComponent> foots)
    {
        return foots.Comp.Solution.Volume.Float();
    }

    private async Task<float> GetVolume(SharedSolutionContainerSystem solutions, Entity<SolutionComponent> foots)
    {
        var volume = 0f;
        await Server.WaitAssertion(() => volume = foots.Comp.Solution.Volume.Float());
        return volume;
    }

    private async Task<int> CountFootprints()
    {
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<FootprintComponent>();
            while (query.MoveNext(out _, out _))
                count++;
        });
        return count;
    }
}
