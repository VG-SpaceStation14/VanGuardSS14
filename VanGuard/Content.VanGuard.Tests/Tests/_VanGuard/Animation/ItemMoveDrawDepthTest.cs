#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Animations;
using Content.IntegrationTests.Fixtures;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

[TestFixture]
public sealed class ItemMoveDrawDepthTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: ItemMoveAnimationTestStorage
  name: box
  components:
  - type: EntityStorage
";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [Test]
    public async Task DropSettleRunsAboveThePlayerAndRestoresDepth()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid player = default;
        var originalDepth = 0;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var xform = SComp<TransformComponent>(player);
            item = SSpawnAtPosition("Crowbar", xform.Coordinates.Offset(new Vector2(0.5f, 0f)));
            var hands = SComp<HandsComponent>(player);
            SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            originalDepth = CComp<SpriteComponent>(ToClientUid(item)).DrawDepth;
        });

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            var anims = CEntMan.System<AnimationPlayerSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(anims.HasRunningAnimation(clientItem, "vg-item-drop-settle"), Is.True,
                    "drop settle should be playing");
                Assert.That(CComp<SpriteComponent>(clientItem).DrawDepth, Is.GreaterThan((int) ContentDrawDepth.Mobs),
                    "drop settle should render above the player");
            });
        });

        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);

            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.System<AnimationPlayerSystem>().HasRunningAnimation(clientItem, "vg-item-drop-settle"),
                    Is.False, "drop settle should finish");
                Assert.That(CComp<SpriteComponent>(clientItem).DrawDepth, Is.EqualTo(originalDepth),
                    "drop settle should restore the original draw depth");
            });
        });
    }

    [Test]
    public async Task DropAtTargetStartsSettleAboveThePlayer()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var xform = SComp<TransformComponent>(player);
            item = SSpawnAtPosition("Crowbar", xform.Coordinates.Offset(new Vector2(0.5f, 0f)));
            var hands = SComp<HandsComponent>(player);
            SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!);
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var target = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.System<AnimationPlayerSystem>().HasRunningAnimation(clientItem, "vg-item-drop-settle"),
                    Is.True, "targeted drop should start a settle");
                Assert.That(CComp<SpriteComponent>(clientItem).DrawDepth, Is.GreaterThan((int) ContentDrawDepth.Mobs),
                    "targeted drop should render above the player");
            });
        });
    }

    [Test]
    public async Task TablePlacementStartsSettleAboveThePlayer()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid table = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;
            table = SSpawnAtPosition("Table", coords.Offset(new Vector2(1f, 0f)));
            item = SSpawnAtPosition("Crowbar", coords.Offset(new Vector2(0.5f, 0f)));

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);

            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractUsing(
                player,
                item,
                table,
                SComp<TransformComponent>(table).Coordinates,
                checkCanInteract: false,
                checkCanUse: false), Is.True);
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(player, item), Is.False,
                "the item should have been placed on the table");
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.System<AnimationPlayerSystem>().HasRunningAnimation(clientItem, "vg-item-drop-settle"),
                    Is.True, "table placement should start a settle");
                Assert.That(CComp<SpriteComponent>(clientItem).DrawDepth, Is.GreaterThan((int) ContentDrawDepth.Mobs),
                    "table placement should render above the player");
            });
        });
    }

    [Test]
    public async Task StorageInsertStartsCopyAboveThePlayer()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;
            item = SSpawnAtPosition("Crowbar", coords.Offset(new Vector2(0.5f, 0f)));
            backpack = SSpawnAtPosition("ClothingBackpack", coords.Offset(new Vector2(-0.5f, 0f)));

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack,
                item,
                out _,
                user: player,
                storageComp: SComp<StorageComponent>(backpack)), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var found = false;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out _, out _, out var sprite))
            {
                if (sprite.DrawDepth <= (int) ContentDrawDepth.Mobs)
                    continue;

                found = true;
                break;
            }

            Assert.That(found, Is.True, "storage insert should create a copy above the player");
        });
    }

    [Test]
    public async Task EntityStorageCloseStartsCopyAboveThePlayer()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid box = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f));
            box = SSpawnAtPosition("ItemMoveAnimationTestStorage", coords);
            item = SSpawnAtPosition("Crowbar", coords);

            var storage = SEntMan.System<EntityStorageSystem>();
            storage.OpenStorage(box);
            storage.CloseStorage(box);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var found = false;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out _, out _, out var sprite))
            {
                if (sprite.DrawDepth <= (int) ContentDrawDepth.Mobs)
                    continue;

                found = true;
                break;
            }

            Assert.That(found, Is.True, "closing a closet should create a copy above the player");
        });
    }
}
