#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._VanGuard.Blood;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Melee.Events;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Blood;

[TestFixture]
[NonParallelizable]
public sealed class BloodSplatTest : GameTest
{
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task TouchingAWallWithBloodyHandsLeavesBloodAndEvidence()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "TEST-DNA");

            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null, "bloody hands must leave a splash on the wall");
            Assert.That(SEntMan.GetComponent<BloodSplatComponent>(decal!.Value).Color, Is.EqualTo(Color.Red),
                "the splash must keep the colour of the blood it came from");

            var forensics = SEntMan.GetComponent<ForensicsComponent>(wall);
            Assert.That(forensics.DNAs, Does.Contain("TEST-DNA"), "the wall must keep the DNA as evidence");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.HandLevel, Is.LessThan(1f), "leaving a splash must use up hand blood");
        });
    }

    [Test]
    public async Task CleanHandsDoNotLeaveBlood()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(wall), Is.Null, "clean hands must not leave blood on a wall");
        });
    }

    [Test]
    public async Task WallBloodDisappearsWithTheWall()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "WALL-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        EntityUid? decal = null;
        await Server.WaitAssertion(() => decal = FindWallSplat(wall));
        Assert.That(decal, Is.Not.Null);

        await Server.WaitPost(() => SEntMan.QueueDeleteEntity(wall));
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(decal!.Value), Is.False,
                "a splash parented to a wall must be deleted with it");
        });
    }

    [Test]
    public async Task BloodyHitSplattersTheFloorAndTheWallAhead()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid wall = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, attacker, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(attacker, ev);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0),
                "a bloody hit must leave a splash on the floor under the victim");
            Assert.That(FindWallSplat(wall), Is.Not.Null,
                "the splash flying forward must land on the wall ahead");
        });
    }

    [Test]
    public async Task BloodyHitSplattersOnlyAfterEnoughDamage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.Zero,
                "one light hit is not enough blood loss to throw a splash");
        });

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0),
                "enough accumulated damage must throw blood");
        });
    }

    [Test]
    public async Task WallBloodIsCappedPerWall()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "CAP-DNA");

            for (var i = 0; i < 6; i++)
                SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var count = 0;
            var children = SEntMan.GetComponent<TransformComponent>(wall).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (SEntMan.HasComponent<BloodSplatComponent>(child))
                    count++;
            }

            children.Dispose();

            Assert.That(count, Is.LessThanOrEqualTo(4), "a wall must not accumulate an unbounded pile of splashes");
        });
    }

    [Test]
    public async Task WashingHandsRemovesBlood()
    {
        var (mob, _) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "WASH-ME");

            SEntMan.System<Content.Shared._VanGuard.Washing.SharedWashingSystem>().Wash(mob, 0f, 1f);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.HandLevel, Is.Zero, "washing must clear blood off the hands");
            Assert.That(contamination.HandDna, Is.Empty, "washing must clear the hand DNA evidence");
        });
    }

    [Test]
    public async Task MopWipesWallBlood()
    {
        var (mob, wall) = await SpawnSetup();
        EntityUid mop = default;

        await Server.WaitPost(() =>
        {
            mop = SSpawnAtPosition("MopItem", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            MakeHandsBloody(mob, "MOP-DNA");

            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(wall).Coordinates;
            var ev = new AfterInteractEvent(mob, mop, wall, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(mop, ev, true);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(wall), Is.Null, "a mop must wipe wall blood");
        });
    }

    private void MakeHandsBloody(EntityUid mob, string dna)
    {
        var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
        contamination.HandLevel = 1f;
        contamination.HandColor = Color.Red;
        contamination.HandReagents.Add("Blood");
        contamination.HandDna.Add(dna);
    }

    private EntityUid? FindWallSplat(EntityUid wall)
    {
        var children = SEntMan.GetComponent<TransformComponent>(wall).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (SEntMan.HasComponent<BloodSplatComponent>(child))
            {
                children.Dispose();
                return child;
            }
        }

        children.Dispose();
        return null;
    }

    private int CountFloorSplats(EntityUid victim)
    {
        var center = SEntMan.GetComponent<TransformComponent>(victim).Coordinates;
        var count = 0;

        var query = SEntMan.EntityQueryEnumerator<BloodSplatComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var parent = SEntMan.GetComponent<TransformComponent>(uid).ParentUid;
            if (parent == victim || SEntMan.HasComponent<Content.Shared.Wall.WallComponent>(parent))
                continue;

            var position = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            if (!position.TryDistance(SEntMan, center, out var distance) || distance > 1.5f)
                continue;

            count++;
        }

        return count;
    }

    private async Task<(EntityUid Mob, EntityUid Wall)> SpawnSetup()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid wall = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);
        return (mob, wall);
    }
}
