#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Holosign;
using Content.Shared.Storage.Components;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Cargo;

/// <summary>
///     Covers holographic cargo crate projector prototype wiring and runtime
///     components of the spawned holographic crate.
/// </summary>
[TestFixture]
public sealed class HoloCargoProjectorTest : GameTest
{
    private static readonly EntProtoId Projector = "HoloprojectorCargo";
    private static readonly EntProtoId ProjectorEmpty = "HoloprojectorCargoEmpty";
    private static readonly EntProtoId HoloCrate = "HoloCrateCargo";
    private static readonly EntProtoId StandardCrate = "CrateGeneric";

    [Test]
    public void ProjectorPrototypeIsValid()
    {
        Assert.That(SProtoMan.HasIndex(Projector), Is.True,
            "HoloprojectorCargo prototype must exist");
        Assert.That(SProtoMan.HasIndex(ProjectorEmpty), Is.True,
            "HoloprojectorCargoEmpty prototype must exist");
        Assert.That(SProtoMan.HasIndex(HoloCrate), Is.True,
            "HoloCrateCargo prototype must exist");
    }

    [Test]
    public void ProjectorTargetsHoloCratePrototype()
    {
        var projectorProto = SProtoMan.Index<EntityPrototype>(Projector);
        Assert.That(projectorProto.TryComp<HolosignProjectorComponent>(out var component, SEntMan.ComponentFactory),
            Is.True, "HoloprojectorCargo must have HolosignProjectorComponent");
        Assert.That(component!.SignProto, Is.EqualTo(HoloCrate),
            "HoloprojectorCargo must target HoloCrateCargo");
        Assert.That(component.ChargeUse, Is.EqualTo(300),
            "HoloprojectorCargo must drain 300 charge per use");
    }

    [Test]
    public void HoloCrateHasSixtySlotCapacity()
    {
        var crateProto = SProtoMan.Index<EntityPrototype>(HoloCrate);
        Assert.That(crateProto.TryComp<EntityStorageComponent>(out var storage, SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have EntityStorageComponent");
        Assert.That(storage!.Capacity, Is.EqualTo(60),
            "HoloCrateCargo capacity must be 60");
    }

    [Test]
    public void HoloCrateHasTriggerOnSpawnAndTimerTrigger()
    {
        var crateProto = SProtoMan.Index<EntityPrototype>(HoloCrate);
        Assert.That(crateProto.HasComp<TriggerOnSpawnComponent>(SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have TriggerOnSpawnComponent");
        Assert.That(crateProto.TryComp<TimerTriggerComponent>(out var timer, SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have TimerTriggerComponent");
        Assert.That(timer!.Delay, Is.EqualTo(System.TimeSpan.FromSeconds(300)),
            "HoloCrateCargo lifetime must be 300 seconds");
        Assert.That(timer.KeyOut, Is.EqualTo("timer"),
            "HoloCrateCargo timer must emit 'timer' key");
    }

    [Test]
    public void HoloCrateHasDamageEmptyAndDeleteTriggers()
    {
        var crateProto = SProtoMan.Index<EntityPrototype>(HoloCrate);
        Assert.That(crateProto.HasComp<DamageOnTriggerComponent>(SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have DamageOnTriggerComponent");
        Assert.That(crateProto.HasComp<EmptyContainersOnTriggerComponent>(SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have EmptyContainersOnTriggerComponent");
        Assert.That(crateProto.HasComp<DeleteOnTriggerComponent>(SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have DeleteOnTriggerComponent");
    }

    [Test]
    public void StandardCargoCrateKeepsThirtySlotCapacity()
    {
        var crateProto = SProtoMan.Index<EntityPrototype>(StandardCrate);
        Assert.That(crateProto.TryComp<EntityStorageComponent>(out var storage, SEntMan.ComponentFactory),
            Is.True, "CrateGeneric must have EntityStorageComponent");
        Assert.That(storage!.Capacity, Is.EqualTo(30),
            "CrateGeneric must keep default capacity of 30");
    }

    [Test]
    public void HoloCrateDoesNotCollide()
    {
        var crateProto = SProtoMan.Index<EntityPrototype>(HoloCrate);
        Assert.That(crateProto.TryComp<PhysicsComponent>(out var physics, SEntMan.ComponentFactory),
            Is.True, "HoloCrateCargo must have PhysicsComponent");
        Assert.That(physics!.CanCollide, Is.False,
            "HoloCrateCargo must be passable (CanCollide == false) so players can walk through it when closed");
    }

    [Test]
    public async Task HoloCrateSpawnsAndStartsCountdown()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crate = default;

        await Server.WaitPost(() =>
        {
            crate = SSpawnAtPosition(HoloCrate, map.GridCoords);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(crate), Is.True, "crate must exist after spawn");
            Assert.That(SEntMan.HasComponent<TimerTriggerComponent>(crate), Is.True,
                "crate must keep TimerTriggerComponent at runtime");
            Assert.That(SEntMan.HasComponent<EntityStorageComponent>(crate), Is.True,
                "crate must keep EntityStorageComponent at runtime");

            var storage = SEntMan.GetComponent<EntityStorageComponent>(crate);
            Assert.That(storage.Capacity, Is.EqualTo(60),
                "spawned crate capacity must still be 60");
        });
    }
}
