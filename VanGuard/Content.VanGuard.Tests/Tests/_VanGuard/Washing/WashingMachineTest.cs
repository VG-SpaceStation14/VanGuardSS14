#nullable enable
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Server._VanGuard.Washing;
using Content.Shared.Construction.Components;
using Content.Shared.Interaction;
using Robust.Shared.Containers;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Washing;

[TestFixture]
public sealed class WashingMachineTest : GameTest
{
    [Test]
    public async Task WashingMachineCanBeUnanchored()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid machine = default;
        EntityUid wrench = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            machine = SSpawnAtPosition("VGWashingMachine", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            wrench = SSpawnAtPosition("Wrench", map.GridCoords);

            var ev = new InteractUsingEvent(mob, wrench, machine,
                SEntMan.GetComponent<TransformComponent>(machine).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(machine, ev);
        });

        await RunSeconds(3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(machine).Anchored, Is.False,
                "a wrench must unbolt the machine from the floor");
        });
    }

    [Test]
    public async Task WashingMachineCleansTheLaundry()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid machine = default;
        EntityUid jumpsuit = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            machine = SSpawnAtPosition("VGWashingMachine", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            jumpsuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);

            // The door has to be open to load laundry.
            SEntMan.GetComponent<WashingMachineComponent>(machine).Open = true;

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(jumpsuit);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (jumpsuit, contamination), 0.9f, Color.Red, "Blood");

            var ev = new InteractUsingEvent(mob, jumpsuit, machine,
                SEntMan.GetComponent<TransformComponent>(jumpsuit).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(machine, ev);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<WashingMachineComponent>(machine);
            Assert.That(component.HasItems, Is.True, "the machine must accept laundry");

            Assert.That(SEntMan.HasComponent<AnchorableComponent>(machine), Is.True,
                "the machine must be unboltable from the floor like other machines");

            // Tools must not be swallowed by the drum; they are for construction instead.
            var crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            var tool = new InteractUsingEvent(mob, crowbar, machine,
                SEntMan.GetComponent<TransformComponent>(crowbar).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(machine, tool);

            var container = SEntMan.System<SharedContainerSystem>();
            Assert.That(container.TryGetContainingContainer(crowbar, out var inside), Is.False,
                $"the washing machine must not accept tools into the drum (inside {inside?.Owner} id {inside?.ID})");

            var system = SEntMan.System<WashingMachineSystem>();
            Assert.That(system.TryStartWash((machine, component), mob), Is.False,
                "an open machine must not start washing");

            component.Open = false;
        });

        await Server.WaitPost(() =>
        {
            var system = SEntMan.System<WashingMachineSystem>();
            var component = SEntMan.GetComponent<WashingMachineComponent>(machine);
            Assert.That(system.TryStartWash((machine, component), mob), Is.True,
                "the machine must start a wash cycle");
        });

        await RunSeconds(21f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(jumpsuit).Level, Is.Zero,
                "the washing machine must clean the laundry");
            Assert.That(SEntMan.GetComponent<WashingMachineComponent>(machine).Busy, Is.False,
                "the cycle must finish");
        });
    }
}
