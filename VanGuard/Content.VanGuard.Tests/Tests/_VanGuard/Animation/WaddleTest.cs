#nullable enable
using System.Numerics;
using Content.Server._VanGuard.Animation.Waddle;
using Content.Shared._VanGuard.Animation.Waddle;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

[TestFixture]
[NonParallelizable]
public sealed class WaddleTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task ClownShoesGrantAndRemoveWaddle()
    {
        var (mob, _) = await CreateMob();

        Assert.That(await HasWaddle(mob), Is.False);

        var shoes = await SpawnOn(mob, "ClothingShoesClown");
        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);
        Assert.That(await HasWaddle(mob), Is.True, "clown shoes must grant the waddle component");

        await RunTicksSync(3);
        Assert.That(await HasClientWaddle(mob), Is.True, "the client must receive the waddle component");

        Assert.That(await Unequip(mob, "shoes"), Is.True);
        await RunTicksSync(3);
        Assert.That(await HasWaddle(mob), Is.False, "removing the last waddle source must remove the component");
        Assert.That(await HasClientWaddle(mob), Is.False);
    }

    [Test]
    public async Task SlippersGrantWaddleWithCustomTilt()
    {
        var (mob, _) = await CreateMob();
        var slippers = await SpawnOn(mob, "ClothingShoeSlippersDuck");

        Assert.That(await Equip(mob, slippers, "shoes"), Is.True);

        var tilt = 0f;
        await Server.WaitAssertion(() =>
            tilt = SEntMan.GetComponent<WaddleAnimationComponent>(mob).Tilt);

        Assert.That(tilt, Is.EqualTo(10f), "slipper overrides from YAML must reach the wearer");
    }

    [Test]
    public async Task OrdinaryShoesDoNotGrantWaddle()
    {
        var (mob, _) = await CreateMob();
        var shoes = await SpawnOn(mob, "ClothingShoesBootsJack");

        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);
        Assert.That(await HasWaddle(mob), Is.False);
    }

    [Test]
    public async Task WaddleStopsWhenDowned()
    {
        var (mob, _) = await CreateMob();
        var shoes = await SpawnOn(mob, "ClothingShoesClown");
        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);

        await SetWaddling(mob, true);
        Assert.That(await GetWaddling(mob), Is.True);

        await RunTicksSync(3);
        await Client.WaitAssertion(() =>
        {
            var comp = CComp<WaddleAnimationComponent>(ToClientUid(mob));
            Assert.That(comp.VisualActive, Is.True, "the client should be playing the waddle animation");
        });

        await Server.WaitPost(() =>
            SEntMan.System<StandingStateSystem>().Down(mob, playSound: false, dropHeldItems: false));
        await RunTicksSync(5);

        Assert.That(await GetWaddling(mob), Is.False, "downed entities must stop waddling");
        await Client.WaitAssertion(() =>
        {
            var comp = CComp<WaddleAnimationComponent>(ToClientUid(mob));
            Assert.That(comp.VisualActive, Is.False, "the client animation must stop on downing");
        });
    }

    [Test]
    public async Task WaddleStopsWhenUnequipped()
    {
        var (mob, _) = await CreateMob();
        var shoes = await SpawnOn(mob, "ClothingShoesClown");
        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);

        await SetWaddling(mob, true);
        await RunTicksSync(3);

        Assert.That(await Unequip(mob, "shoes"), Is.True);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<WaddleAnimationComponent>(ToClientUid(mob)), Is.False);
        });
    }

    private async Task<(EntityUid Mob, EntityUid Grid)> CreateMob()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var gravity = SEntMan.TryGetComponent<GravityComponent>(map.Grid, out var existing)
                ? existing
                : SEntMan.AddComponent<GravityComponent>(map.Grid);
            gravity!.Enabled = true;

            mob = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunTicksSync(3);
        return (mob, map.Grid);
    }

    private async Task<EntityUid> SpawnOn(EntityUid owner, string prototype)
    {
        EntityUid spawned = default;
        await Server.WaitPost(() =>
        {
            spawned = SEntMan.SpawnEntity(prototype, SComp<TransformComponent>(owner).Coordinates);
        });

        return spawned;
    }

    private async Task<bool> Equip(EntityUid wearer, EntityUid item, string slot)
    {
        var equipped = false;
        await Server.WaitPost(() =>
        {
            equipped = SEntMan.System<InventorySystem>().TryEquip(wearer, item, slot);
        });

        return equipped;
    }

    private async Task<bool> Unequip(EntityUid wearer, string slot)
    {
        var removed = false;
        await Server.WaitPost(() =>
        {
            removed = SEntMan.System<InventorySystem>().TryUnequip(wearer, slot);
        });

        return removed;
    }

    private async Task<bool> HasWaddle(EntityUid mob)
    {
        var has = false;
        await Server.WaitAssertion(() => has = SEntMan.HasComponent<WaddleAnimationComponent>(mob));
        return has;
    }

    private async Task<bool> HasClientWaddle(EntityUid mob)
    {
        var has = false;
        await Client.WaitAssertion(() =>
            has = CEntMan.HasComponent<WaddleAnimationComponent>(ToClientUid(mob)));
        return has;
    }

    private async Task<bool> GetWaddling(EntityUid mob)
    {
        var waddling = false;
        await Server.WaitAssertion(() =>
            waddling = SEntMan.GetComponent<WaddleAnimationComponent>(mob).IsWaddling);
        return waddling;
    }

    private async Task SetWaddling(EntityUid mob, bool waddling)
    {
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<WaddleAnimationComponent>(mob);
            SEntMan.System<WaddleAnimationSystem>().SetWaddling((mob, comp), waddling);
        });
    }
}
