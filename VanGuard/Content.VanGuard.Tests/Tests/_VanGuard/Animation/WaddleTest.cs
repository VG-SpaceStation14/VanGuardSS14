#nullable enable
using System.Numerics;
using Content.Server._VanGuard.Animation.Waddle;
using Content.Shared._VanGuard.Animation.Waddle;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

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
    public async Task DefaultAmplitudeIsHalved()
    {
        var (mob, _) = await CreateMob();
        var shoes = await SpawnOn(mob, "ClothingShoesClown");
        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WaddleAnimationComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Tilt, Is.EqualTo(9f));
                Assert.That(comp.Hop.Y, Is.EqualTo(0.11f));
            });
        });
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

        Assert.That(tilt, Is.EqualTo(5f), "slipper overrides from YAML must reach the wearer");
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

        await StartMoving(mob);
        Assert.That(await GetWaddling(mob), Is.True);

        await Client.WaitAssertion(() =>
        {
            var comp = CComp<WaddleAnimationComponent>(ToClientUid(mob));
            Assert.That(comp.VisualActive, Is.True, "moving in waddle shoes must apply the pose");
        });

        await Server.WaitPost(() =>
            SEntMan.System<StandingStateSystem>().Down(mob, playSound: false, dropHeldItems: false));
        await RunTicksSync(5);

        Assert.That(await GetWaddling(mob), Is.False, "downed entities must stop waddling");
        await Client.WaitAssertion(() =>
        {
            var comp = CComp<WaddleAnimationComponent>(ToClientUid(mob));
            Assert.That(comp.VisualActive, Is.False, "the client pose must be reset on downing");
        });
    }

    [Test]
    public async Task WaddleStopsWhenUnequipped()
    {
        var (mob, _) = await CreateMob();
        var shoes = await SpawnOn(mob, "ClothingShoesClown");
        Assert.That(await Equip(mob, shoes, "shoes"), Is.True);

        await StartMoving(mob);

        Assert.That(await Unequip(mob, "shoes"), Is.True);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<WaddleAnimationComponent>(ToClientUid(mob)), Is.False);
        });
    }

    [Test]
    public async Task StepCadenceUsesRunningFootstepDistance()
    {
        var item = await CreateWaddleItem();
        await SetStepDistances(item, walking: 1.0f, running: 0.5f);

        for (var i = 0; i < 5; i++)
            await MoveBy(item, 0.11f);

        await RunTicksSync(2);
        var diag = await GetClientDiagnostics(item);
        Assert.That(diag.StepSign, Is.EqualTo(-1),
            $"0.55 units must complete one 0.5-unit running step (walked={diag.WalkedDistance}, waddling={diag.Waddling}, active={diag.Active}, hasLast={diag.HasLast})");

        for (var i = 0; i < 5; i++)
            await MoveBy(item, 0.11f);

        await RunTicksSync(2);
        diag = await GetClientDiagnostics(item);
        Assert.That(diag.StepSign, Is.EqualTo(1),
            $"1.1 units must complete two 0.5-unit running steps (walked={diag.WalkedDistance}, waddling={diag.Waddling}, active={diag.Active}, hasLast={diag.HasLast})");
    }

    [Test]
    public async Task StepCadenceUsesWalkingFootstepDistance()
    {
        var item = await CreateWaddleItem();
        await SetStepDistances(item, walking: 1.0f, running: 0.5f);
        await SetWalkMode(item, true);

        for (var i = 0; i < 5; i++)
            await MoveBy(item, 0.11f);

        await RunTicksSync(2);
        var diag = await GetClientDiagnostics(item);
        Assert.That(diag.StepSign, Is.EqualTo(1),
            $"0.55 units is only half of the 1.0-unit walking step (walked={diag.WalkedDistance}, waddling={diag.Waddling}, active={diag.Active}, hasLast={diag.HasLast})");

        for (var i = 0; i < 5; i++)
            await MoveBy(item, 0.11f);

        await RunTicksSync(2);
        diag = await GetClientDiagnostics(item);
        Assert.That(diag.StepSign, Is.EqualTo(-1),
            $"1.1 units must complete one 1.0-unit walking step (walked={diag.WalkedDistance}, waddling={diag.Waddling}, active={diag.Active}, hasLast={diag.HasLast})");
    }

    [Test]
    public async Task PoseStaysWithinHalvedAmplitude()
    {
        var item = await CreateWaddleItem();
        await SetStepDistances(item, walking: 0.5f, running: 0.5f);

        for (var i = 0; i < 3; i++)
            await MoveBy(item, 0.11f);

        await RunTicksSync(2);
        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(item));
            Assert.Multiple(() =>
            {
                Assert.That(sprite.Offset.Length(), Is.LessThanOrEqualTo(0.1101f),
                    "the hop must stay within the halved amplitude");
                Assert.That(Math.Abs(sprite.Rotation.Degrees), Is.LessThanOrEqualTo(9.001f),
                    "the tilt must stay within the halved amplitude");
            });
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

    private async Task<EntityUid> CreateWaddleItem()
    {
        var map = await Pair.CreateTestMap();
        EntityUid item = default;

        await Server.WaitPost(() =>
        {
            item = SSpawnAtPosition("Paper", new EntityCoordinates(map.Grid, Vector2.Zero));
            SEntMan.RemoveComponent<PhysicsComponent>(item);
            SEntMan.RemoveComponent<FixturesComponent>(item);

            var waddle = SEntMan.AddComponent<WaddleAnimationComponent>(item);
            waddle.IsWaddling = true;
            SEntMan.AddComponent<MobMoverComponent>(item);
            var input = SEntMan.AddComponent<InputMoverComponent>(item);
            input.HeldMoveButtons = MoveButtons.Right;
            SEntMan.Dirty(item, input);
            SEntMan.Dirty(item, waddle);
        });

        await RunTicksSync(3);
        return item;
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

    private async Task StartMoving(EntityUid mob)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<InputMoverComponent>(mob).HeldMoveButtons = MoveButtons.Right;
        });

        await SetWaddling(mob, true);
        await RunTicksSync(10);
    }

    private async Task SetWalkMode(EntityUid item, bool walking)
    {
        await Server.WaitPost(() =>
        {
            var input = SEntMan.GetComponent<InputMoverComponent>(item);
            input.HeldMoveButtons = walking
                ? MoveButtons.Walk | MoveButtons.Right
                : MoveButtons.Right;
            SEntMan.Dirty(item, input);
        });

        await RunTicksSync(2);
    }

    private async Task SetStepDistances(EntityUid item, float walking, float running)
    {
        await Server.WaitPost(() =>
        {
            var mover = SEntMan.GetComponent<MobMoverComponent>(item);
            mover.StepSoundMoveDistanceWalking = walking;
            mover.StepSoundMoveDistanceRunning = running;
            SEntMan.Dirty(item, mover);
        });

        await RunTicksSync(2);
    }

    private async Task MoveBy(EntityUid item, float dx)
    {
        await Server.WaitPost(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetWorldPosition(item, transform.GetWorldPosition(item) + new Vector2(dx, 0f));
        });

        await RunTicksSync(2);
    }

    private async Task<(int StepSign, float WalkedDistance, bool Waddling, bool Active, bool HasLast)> GetClientDiagnostics(EntityUid item)
    {
        var result = default((int, float, bool, bool, bool));
        await Client.WaitAssertion(() =>
        {
            var comp = CComp<WaddleAnimationComponent>(ToClientUid(item));
            result = (comp.StepSign, comp.WalkedDistance, comp.IsWaddling, comp.VisualActive, comp.HasLastPosition);
        });
        return result;
    }
}
