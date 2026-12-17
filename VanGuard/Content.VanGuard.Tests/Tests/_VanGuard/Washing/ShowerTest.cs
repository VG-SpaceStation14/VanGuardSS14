#nullable enable
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Chemistry.Components;
using Content.Shared.Rotatable;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle.Components;

using Content.Shared.Item.ItemToggle;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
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
    public async Task ShowerHasNoTankSoItCannotRunDry()
    {
        var (_, shower, _) = await SpawnShower();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SolutionComponent>(shower), Is.False,
                "a shower without a tank can never run dry");
        });
    }

    [Test]
    public async Task ShowerCanBeRotatedWhileAnchored()
    {
        var (_, shower, _) = await SpawnShower();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<RotatableComponent>(shower, out var rotatable), Is.True);
            Assert.That(rotatable!.RotateWhileAnchored, Is.True,
                "a wall-mounted shower must be rotatable by hand, otherwise every shower stays south");
        });
    }

    [Test]
    public async Task ShowerWaterFollowsTheFixturesRotation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid shower = default;

        await Server.WaitPost(() =>
        {
            // Spawn the shower already rotated: MapInit creates the water child while the fixture
            // is facing east, which used to leave the water at world rotation zero.
            shower = SEntMan.SpawnAttachedTo("VGShower", map.GridCoords, rotation: Angle.FromDegrees(90));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var water = FindServerWater(shower);
            Assert.That(water, Is.Not.Null, "the shower must have a separate water entity");

            var transforms = SEntMan.System<SharedTransformSystem>();
            var showerRotation = transforms.GetWorldRotation(SEntMan.GetComponent<TransformComponent>(shower));
            var waterRotation = transforms.GetWorldRotation(SEntMan.GetComponent<TransformComponent>(water!.Value));

            Assert.That(showerRotation.Theta, Is.EqualTo(Math.PI / 2).Within(0.001));
            Assert.That(waterRotation.Theta, Is.EqualTo(showerRotation.Theta).Within(0.001),
                "the water sprite must face the same direction as its shower");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(shower, Angle.FromDegrees(180));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var water = FindServerWater(shower);
            Assert.That(water, Is.Not.Null);

            var transforms = SEntMan.System<SharedTransformSystem>();
            var showerRotation = transforms.GetWorldRotation(SEntMan.GetComponent<TransformComponent>(shower));
            var waterRotation = transforms.GetWorldRotation(SEntMan.GetComponent<TransformComponent>(water!.Value));

            Assert.That(waterRotation.Theta, Is.EqualTo(showerRotation.Theta).Within(0.001),
                "rotating the shower must rotate the water with it");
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

        await Client.WaitAssertion(() =>
        {
            Assert.That(WaterLayerVisible(shower), Is.True, "a shower on a wall must be able to run");
        });
    }

    [Test]
    public async Task TogglingTheShowerShowsAndHidesTheWaterLayer()
    {
        var (_, shower, _) = await SpawnShower();

        await Client.WaitAssertion(() =>
        {
            Assert.That(WaterLayerVisible(shower), Is.False, "an idle shower must not show water");
        });

        await SetShowerActive(shower, true);
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            Assert.That(WaterLayerVisible(shower), Is.True, "a running shower must show its water layer");
        });

        await SetShowerActive(shower, false);
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            Assert.That(WaterLayerVisible(shower), Is.False, "the water layer must disappear when the shower is off");
        });
    }

    private EntityUid? FindServerWater(EntityUid shower)
    {
        var children = SEntMan.GetComponent<TransformComponent>(shower).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!SEntMan.HasComponent<ShowerWaterComponent>(child))
                continue;

            children.Dispose();
            return child;
        }

        children.Dispose();
        return null;
    }

    private EntityUid? FindClientWater(EntityUid shower)
    {
        var clientShower = ToClientUid(shower);
        var children = CEntMan.GetComponent<TransformComponent>(clientShower).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!CEntMan.HasComponent<ShowerWaterComponent>(child))
                continue;

            children.Dispose();
            return child;
        }

        children.Dispose();
        return null;
    }

    private bool WaterLayerVisible(EntityUid shower)
    {
        var water = FindClientWater(shower);
        Assert.That(water, Is.Not.Null, "the shower must have a separate water entity");

        return CEntMan.GetComponent<SpriteComponent>(water!.Value).Visible;
    }

    [Test]
    public async Task ShowerFixtureDrawsBelowMobsAndOnlyWaterDrawsAbove()
    {
        var (_, shower, _) = await SpawnShower();

        await Client.WaitAssertion(() =>
        {
            var clientShower = ToClientUid(shower);
            var fixture = CEntMan.GetComponent<SpriteComponent>(clientShower);
            Assert.That(fixture.DrawDepth, Is.EqualTo((int) ContentDrawDepth.WallMountedItems),
                "the shower fixture must be drawn below mobs");

            var water = FindClientWater(shower);
            Assert.That(water, Is.Not.Null);
            var waterSprite = CEntMan.GetComponent<SpriteComponent>(water!.Value);
            Assert.That(waterSprite.DrawDepth, Is.EqualTo((int) ContentDrawDepth.Effects),
                "only the water layer may be drawn above mobs");

            var state = CEntMan.System<SpriteSystem>().LayerGetRsiState((water.Value, waterSprite), 0);
            Assert.That(state.ToString(), Is.EqualTo("water"),
                "the water entity must actually select the water RSI state");
        });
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
