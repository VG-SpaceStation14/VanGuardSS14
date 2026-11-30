#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Animations;
using Content.IntegrationTests.Fixtures;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

/// <summary>
/// Covers the visual transition mechanics for item moves: drops hide the authoritative item and use a
/// copy above mobs, while pickups/stores use a copy that can overlap the holder.
/// </summary>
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
    public async Task DropHidesItemAndUsesCopy()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid player = default;
        var originalOffset = Vector2.Zero;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var xform = SComp<TransformComponent>(player);
            item = SSpawnAtPosition("Crowbar", xform.Coordinates.Offset(new Vector2(0.5f, 0f)));
            var hands = SComp<HandsComponent>(player);
            SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!);
        });

        // Let the pickup copy finish before testing the drop copy.
        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(item));
            Assert.That(sprite.Visible, Is.True);
            originalOffset = sprite.Offset;
        });

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item), Is.True);
        });

        await RunTicksSync(6);

        EntityUid copy = default;
        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.False,
                    "the authoritative item should be hidden while the copy flies");
                Assert.That(FindCopy(out copy), Is.True, "the drop should create a copy");
                Assert.That(CComp<SpriteComponent>(copy).DrawDepth, Is.GreaterThan((int) ContentDrawDepth.Mobs),
                    "the copy should draw above mobs");
            });
        });

        var firstPosition = default(Vector2);
        await Client.WaitAssertion(() =>
        {
            firstPosition = CComp<TransformComponent>(copy).LocalPosition;
        });

        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<TransformComponent>(copy).LocalPosition, Is.Not.EqualTo(firstPosition),
                "the copy should move during the transition");
        });

        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.True,
                    "the authoritative item should be visible after the copy arrives");
                Assert.That(CComp<SpriteComponent>(clientItem).Offset, Is.EqualTo(originalOffset),
                    "the transition must not leave a sprite offset behind");
                Assert.That(HasCopy(), Is.False, "the copy should be removed when it arrives");
            });
        });
    }

    [Test]
    public async Task TargetDropHidesItemAndUsesCopy()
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

        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            var target = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });

        await RunTicksSync(6);
        await AssertCopyAndHiddenItem(item);
    }

    [Test]
    public async Task TablePlacementHidesItemAndUsesCopy()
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

        await RunTicksSync(6);
        await AssertCopyAndHiddenItem(item);
    }

    [Test]
    public async Task CanceledDropTransitionDoesNotSuppressServerEvent()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;
        EntityCoordinates target = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;
            item = SSpawnAtPosition("Crowbar", coords.Offset(new Vector2(0.5f, 0f)));
            backpack = SSpawnAtPosition("ClothingBackpack", coords.Offset(new Vector2(-0.5f, 0f)));
            target = coords.Offset(new Vector2(1f, 0f));

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        await RunTicksSync(20);

        // First drop starts a transition and records the duplicate-suppression entry.
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });
        await RunTicksSync(6);

        // Directly stash and return the item without raising movement events. The resulting container
        // change simulates a prediction rollback and must cancel the drop transition.
        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(item, SComp<StorageComponent>(backpack).Container), Is.True);
        });
        await RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var coords = SComp<TransformComponent>(player).Coordinates;
            Assert.That(containers.Remove(item, SComp<StorageComponent>(backpack).Container, destination: coords), Is.True);
        });
        await RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var hands = SComp<HandsComponent>(player);
            Assert.That(containers.TryGetContainer(player, hands.ActiveHandId!, out var handContainer), Is.True);
            Assert.That(containers.Insert(item, handContainer!), Is.True);
        });
        await RunTicksSync(2);

        // The second drop to the same target must animate even though the first one is still inside
        // the duplicate-suppression window. A canceled transition must clear that entry.
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });
        await RunTicksSync(6);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.False,
                    "the second drop should hide the item while its copy flies");
                Assert.That(FindCopyOfDepth(out _), Is.True,
                    "the server event must replay after the local transition was canceled");
            });
        });
    }

    [Test]
    public async Task StorageInsertUsesCopyAboveMobs()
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

        await RunTicksSync(6);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopyOfDepth(out _), Is.True, "storage insert should create a copy above mobs");
        });
    }

    [Test]
    public async Task EntityStorageCloseUsesCopyAboveMobs()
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

        await RunTicksSync(6);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopyOfDepth(out _), Is.True, "closing a closet should create a copy above mobs");
        });
    }

    private async Task AssertCopyAndHiddenItem(EntityUid serverItem)
    {
        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(serverItem);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.False,
                    "the authoritative item should be hidden while the copy flies");
                Assert.That(FindCopyOfDepth(out _), Is.True, "the drop should create a copy above mobs");
            });
        });
    }

    private bool FindCopy(out EntityUid copy)
    {
        var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            copy = uid;
            return true;
        }

        copy = default;
        return false;
    }

    private bool FindCopyOfDepth(out EntityUid copy)
    {
        var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
        {
            if (sprite.DrawDepth <= (int) ContentDrawDepth.Mobs)
                continue;

            copy = uid;
            return true;
        }

        copy = default;
        return false;
    }

    private bool HasCopy()
    {
        return CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>().MoveNext(out _, out _);
    }
}
