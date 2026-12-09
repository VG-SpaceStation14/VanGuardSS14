#nullable enable
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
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
    public async Task TogglingTheShowerUpdatesItsSprite()
    {
        var (_, shower, _) = await SpawnShower();

        await Client.WaitAssertion(() =>
        {
            var clientShower = ToClientUid(shower);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientShower);
            Assert.That(sprite.LayerMapTryGet(ToggleableVisuals.Layer, out var layer, false), Is.True);
            Assert.That(sprite[layer].Visible, Is.False, "the water layer must be hidden while the shower is off");
        });

        await SetShowerActive(shower, true);
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var clientShower = ToClientUid(shower);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientShower);
            Assert.That(sprite.LayerMapTryGet(ToggleableVisuals.Layer, out var layer, false), Is.True);
            Assert.That(sprite[layer].Visible, Is.True, "the water layer must show while the shower is running");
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
