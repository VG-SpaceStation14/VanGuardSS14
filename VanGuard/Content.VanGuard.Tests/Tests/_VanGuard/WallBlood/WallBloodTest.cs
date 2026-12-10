#nullable enable
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.WallBlood;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.WallBlood;

[TestFixture]
[NonParallelizable]
public sealed class WallBloodTest : GameTest
{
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
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            contamination.HandLevel = 0.5f;
            contamination.HandColor = Color.Red;
            contamination.HandReagents.Add("Blood");
            contamination.HandDna.Add("TEST-DNA");

            var ev = new InteractHandEvent(mob, wall);
            SEntMan.EventBus.RaiseLocalEvent(wall, ev);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var decal = FindDecal(wall);
            Assert.That(decal, Is.Not.Null, "bloody hands must leave a splash on the wall");
            Assert.That(SEntMan.GetComponent<WallBloodComponent>(decal!.Value).Color, Is.EqualTo(Color.Red),
                "the splash must keep the colour of the blood it came from");

            var forensics = SEntMan.GetComponent<ForensicsComponent>(wall);
            Assert.That(forensics.DNAs, Does.Contain("TEST-DNA"), "the wall must keep the DNA as evidence");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.HandLevel, Is.LessThan(0.5f), "leaving a splash must use up hand blood");
        });
    }

    [Test]
    public async Task CleanHandsDoNotLeaveBlood()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            var ev = new InteractHandEvent(mob, wall);
            SEntMan.EventBus.RaiseLocalEvent(wall, ev);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindDecal(wall), Is.Null, "clean hands must not leave blood on a wall");
        });
    }

    [Test]
    public async Task WallBloodDisappearsWithTheWall()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            contamination.HandLevel = 0.5f;
            contamination.HandColor = Color.Red;
            contamination.HandReagents.Add("Blood");

            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        EntityUid? decal = null;
        await Server.WaitAssertion(() => decal = FindDecal(wall));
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
    public async Task WallBloodIsCappedPerWall()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            contamination.HandLevel = 1f;
            contamination.HandColor = Color.Red;
            contamination.HandReagents.Add("Blood");

            for (var i = 0; i < 5; i++)
                SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var count = 0;
            var children = SEntMan.GetComponent<TransformComponent>(wall).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (SEntMan.HasComponent<WallBloodComponent>(child))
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
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            contamination.HandLevel = 0.5f;
            contamination.HandColor = Color.Red;
            contamination.HandReagents.Add("Blood");
            contamination.HandDna.Add("WASH-ME");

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

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            contamination.HandLevel = 0.5f;
            contamination.HandColor = Color.Red;
            contamination.HandReagents.Add("Blood");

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
            Assert.That(FindDecal(wall), Is.Null, "a mop must wipe wall blood");
        });
    }

    private EntityUid? FindDecal(EntityUid wall)
    {
        var children = SEntMan.GetComponent<TransformComponent>(wall).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (SEntMan.HasComponent<WallBloodComponent>(child))
            {
                children.Dispose();
                return child;
            }
        }

        children.Dispose();
        return null;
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
