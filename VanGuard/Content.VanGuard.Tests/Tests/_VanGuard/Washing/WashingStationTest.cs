#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Footprints;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Washing;

[TestFixture]
[NonParallelizable]
public sealed class WashingStationTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task WashingAtSinkWetsAndCleans()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((mob, contamination), 0.8f, Color.Red);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, null, null, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);

            Assert.That(ev.Verbs, Is.Not.Empty, "a filled sink must offer a wash verb");
            ev.Verbs.First().Act!();
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.GreaterThan(0.5f),
                "washing must soak the mob");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.Zero,
                "washing must rinse contamination off");
        });
    }

    [Test]
    public async Task WashingAtSinkCleansWornClothingAndTheTrail()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;
        EntityUid suit = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, suit, "jumpsuit", silent: true), Is.True);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(suit);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((suit, contamination), 0.8f, Color.Red);

            // Fill the footprint carriers, otherwise there would be nothing for the wash to clear.
            var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(mob);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var water = new Solution();
            water.AddReagent(WaterReagent, FixedPoint2.New(5));

            Assert.That(solutions.TryGetSolution(mob, emitter.FootsSolutionName, out var foots, out _), Is.True);
            Assert.That(solutions.TryGetSolution(mob, emitter.BodySurfaceSolutionName, out var body, out _), Is.True);
            Assert.That(solutions.TryAddSolution(foots!.Value, water.Clone()), Is.True);
            Assert.That(solutions.TryAddSolution(body!.Value, water.Clone()), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, null, null, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);
            ev.Verbs.First().Act!();
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(suit).Level, Is.Zero,
                "washing must clean the clothing the person is wearing");

            var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(mob);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, emitter.FootsSolutionName, out _, out var foots), Is.True);
            Assert.That(solutions.TryGetSolution(mob, emitter.BodySurfaceSolutionName, out _, out var body), Is.True);
            Assert.That(foots!.Volume, Is.EqualTo(FixedPoint2.Zero), "washing must clear the foot carried liquid");
            Assert.That(body!.Volume, Is.EqualTo(FixedPoint2.Zero), "washing must clear the liquid that leaves drag marks");
        });
    }

    [Test]
    public async Task WashingHeldItemAtSinkRemovesStain()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((crowbar, contamination), 0.8f, Color.Red);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, crowbar), Is.True);
        });

        await RunTicksSync(3);

        var verbs = new List<InteractionVerb>();

        await Server.WaitPost(() =>
        {
            var hands = SEntMan.GetComponent<HandsComponent>(mob);
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, crowbar, hands, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);

            Assert.That(ev.Verbs.Count, Is.EqualTo(2),
                "a filled sink must offer both the self wash and the held item wash");
            verbs.AddRange(ev.Verbs);
        });

        // Verbs are a sorted set, so run both instead of relying on their order.
        while (verbs.Count > 0)
        {
            var verb = verbs[0];
            verbs.RemoveAt(0);

            await Server.WaitPost(() => verb.Act!());
            await RunSeconds(3.5f);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(crowbar).Level, Is.Zero,
                "washing a held item at the sink must clean it");
        });
    }

    [Test]
    public async Task ClickingTheSinkWithADirtyItemWashesIt()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((crowbar, contamination), 0.8f, Color.Red);

            var ev = new InteractUsingEvent(mob, crowbar, sink, SEntMan.GetComponent<TransformComponent>(sink).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);
            Assert.That(ev.Handled, Is.True, "clicking the sink with a dirty item must start a wash");
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(crowbar).Level, Is.Zero,
                "the sink must clean the item it was used on");
        });
    }

    [Test]
    public async Task TowelDriesAWetPerson()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid towel = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            towel = SSpawnAtPosition("TowelColorWhite", map.GridCoords);

            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            SEntMan.System<SharedWetnessSystem>().SetWetness((mob, wetness), 1f);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, towel), Is.True);

            var ev = new InteractUsingEvent(mob, towel, mob, SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(mob, ev);
            Assert.That(ev.Handled, Is.True, "using a towel on a wet person must start drying them");
        });

        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.LessThan(1f),
                "the towel must remove some wetness once the wipe finishes");
        });
    }

    [Test]
    public async Task SinkWashesEdibleClothingThroughANormalClick()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;
        EntityUid jumpsuit = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            jumpsuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(jumpsuit);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (jumpsuit, contamination), 0.8f, Color.Red);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, jumpsuit), Is.True);

            // Jumpsuits are edible in this codebase, so the eating handler must not steal the click.
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var sinkCoords = SEntMan.GetComponent<TransformComponent>(sink).Coordinates;
            Assert.That(interaction.InteractUsing(mob, jumpsuit, sink, sinkCoords), Is.True,
                "clicking the sink with a dirty uniform must start washing it");
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(jumpsuit).Level, Is.Zero,
                "the sink must wash the uniform it was used on");
        });
    }

    [Test]
    public async Task TowelDriesThroughTheNormalInteraction()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid towel = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            towel = SSpawnAtPosition("TowelColorWhite", map.GridCoords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, towel), Is.True);

            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            SEntMan.System<SharedWetnessSystem>().SetWetness((mob, wetness), 1f);

            // Go through the real interaction path, which the absorbent mop handling used to swallow.
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var coordinates = SEntMan.GetComponent<TransformComponent>(mob).Coordinates;
            Assert.That(interaction.InteractUsing(mob, towel, mob, coordinates), Is.True,
                "the towel must take the interaction before the edible clothing handler");

            Assert.That(SEntMan.TryGetComponent<DoAfterComponent>(mob, out var doAfters), Is.True,
                "the towel must start a drying do-after");
            Assert.That(doAfters!.DoAfters.Count, Is.EqualTo(1),
                "the drying do-after must be running");
        });

        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.Zero,
                "a towel used through a normal click must soak up all the water");
        });
    }

    [Test]
    public async Task WashingShoesClearsTheFootprintReservoir()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shoes = SSpawnAtPosition("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            // Fill the reservoir as if the character had walked through a puddle.
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, "foots", out var foots, out _), Is.True);
            solutions.TryAddReagent(foots!.Value, "Water", FixedPoint2.New(5), out _);

            SEntMan.System<SharedWashingSystem>().Wash(shoes, 0f, 1f, washEquipment: false);
        });

        await Server.WaitAssertion(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, "foots", out _, out var foots), Is.True);
            Assert.That(foots!.Volume.Float(), Is.Zero,
                "washing the shoes must clear the liquids that leave tracks behind");
        });
    }

    [Test]
    public async Task EmptySinkOffersNoWashVerb()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("SinkEmpty", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, null, null, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);

            Assert.That(ev.Verbs, Is.Empty, "a sink without water must not offer a wash verb");
        });
    }
}
