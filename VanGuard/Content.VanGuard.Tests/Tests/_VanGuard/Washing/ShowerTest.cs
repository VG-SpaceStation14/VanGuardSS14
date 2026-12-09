#nullable enable
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle.Components;

using Content.Shared.Item.ItemToggle;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Washing;

[TestFixture]
[NonParallelizable]
public sealed class ShowerTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task RunningShowerWetsGradually()
    {
        var (mob, shower, _) = await SpawnShower();

        await SetShowerActive(shower, true);
        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            Assert.That(wetness.Level, Is.GreaterThan(0.2f), "a running shower must wet the person under it");
            Assert.That(wetness.Level, Is.LessThan(1f), "wetness must build up over time, not instantly");
        });
    }

    [Test]
    public async Task RunningShowerWashesContamination()
    {
        var (mob, shower, _) = await SpawnShower();

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(mob);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((mob, contamination), 1f, Color.Red);
        });

        await SetShowerActive(shower, true);
        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.LessThan(0.2f),
                "a running shower must rinse the contamination off");
        });
    }

    [Test]
    public async Task RunningShowerWashesItemsOnTheFloor()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;
        EntityUid shower = default;

        await Server.WaitPost(() =>
        {
            shower = SSpawnAtPosition("VGShower", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((crowbar, contamination), 0.8f, Color.Red);
        });

        await SetShowerActive(shower, true);
        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(crowbar).Level, Is.LessThan(0.2f),
                "a shower must also rinse off items lying under it");
        });
    }

    [Test]
    public async Task DisabledShowerDoesNotWet()
    {
        var (mob, shower, _) = await SpawnShower();

        await SetShowerActive(shower, false);
        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.Zero,
                "a disabled shower must not wet anyone");
        });
    }

    [Test]
    public async Task ShowerMountedOnAWallCanBeReachedAndTurnedOn()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shower = default;

        await Server.WaitPost(() =>
        {
            var wallCoords = new EntityCoordinates(map.Grid, new Vector2(0f, 0f));
            SSpawnAtPosition("WallSolid", wallCoords);
            shower = SSpawnAtPosition("VGShower", wallCoords);

            // The person stands on the floor tile in front of the wall.
            mob = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0f, -1f)));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(mob, shower), Is.True,
                "the wall the shower is mounted on must not block interacting with it");
        });

        await SetShowerActive(shower, true);
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindSpray(), Is.Not.Null, "a shower on a wall must be able to run");
        });
    }

    [Test]
    public async Task TogglingTheShowerSpawnsAndRemovesTheWaterStream()
    {
        var (_, shower, _) = await SpawnShower();

        Assert.That(await CountSprays(), Is.Zero, "an idle shower must not have a water stream");

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(shower, Angle.FromDegrees(90));
        });

        await SetShowerActive(shower, true);
        await RunTicksSync(3);
        Assert.That(await CountSprays(), Is.EqualTo(1), "a running shower must show its water stream");

        await Server.WaitAssertion(() =>
        {
            var showerRotation = SEntMan.GetComponent<TransformComponent>(shower).LocalRotation;
            var spray = FindSpray();
            Assert.That(spray, Is.Not.Null, "the water stream entity must exist");
            var sprayRotation = SEntMan.GetComponent<TransformComponent>(spray!.Value).LocalRotation;
            Assert.That(sprayRotation.Theta, Is.EqualTo(showerRotation.Theta).Within(0.01),
                "the water stream must face the same way as the shower");
        });

        await SetShowerActive(shower, false);
        await RunTicksSync(3);
        Assert.That(await CountSprays(), Is.Zero, "the water stream must disappear when the shower is turned off");
    }

    private EntityUid? FindSpray()
    {
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == "EffectShowerSpray")
                return uid;
        }

        return null;
    }

    private async Task<int> CountSprays()
    {
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "EffectShowerSpray")
                    count++;
            }
        });

        return count;
    }

    private async Task SetShowerActive(EntityUid shower, bool active)
    {
        await Server.WaitPost(() =>
        {
            var toggle = SEntMan.GetComponent<ItemToggleComponent>(shower);
            var toggled = SEntMan.System<ItemToggleSystem>().TrySetActive((shower, toggle), active, showPopup: false);
            Assert.That(toggled, Is.True, "the shower must be toggleable");
        });
    }

    private async Task<(EntityUid Mob, EntityUid Shower, EntityUid Map)> SpawnShower()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shower = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shower = SSpawnAtPosition("VGShower", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunTicksSync(3);
        return (mob, shower, map.Grid);
    }
}
