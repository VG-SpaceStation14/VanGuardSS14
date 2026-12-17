#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Numerics;
using Content.Client.Animations;
using Content.IntegrationTests.Fixtures;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Client.Animations;
using AnimationClip = Robust.Client.Animations.Animation;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.GameStates;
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
// The draw depth tests wait for a client side copy of an item to appear and to be deleted again.
// Running them in parallel with the other fixtures made them flaky under CI load.
[NonParallelizable]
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
    public async Task PhysicalThrowDoesNotCreateItemMoveCopy()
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
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        await RunTicksSync(20);

        await Client.WaitPost(() =>
        {
            var clientPlayer = ToClientUid(player);
            var input = CEntMan.System<InputSystem>();
            var functionId = Client.Resolve<IInputManager>().NetworkBindMap
                .KeyFunctionID(ContentKeyFunctions.ThrowItemInHand);
            var target = CComp<TransformComponent>(clientPlayer).Coordinates.Offset(new Vector2(2f, 0f));
            var msg = new ClientFullInputCmdMessage(
                Client.Timing.CurTick,
                0,
                functionId,
                target,
                default,
                BoundKeyState.Down,
                EntityUid.Invalid);

            Assert.That(input.HandleInputCommand(Client.Session, ContentKeyFunctions.ThrowItemInHand, msg), Is.False);
        });

        await RunTicksSync(8);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(player, item), Is.False,
                "the server should have thrown the item");
        });

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.System<SharedHandsSystem>().IsHolding(ToClientUid(player), clientItem), Is.False,
                    "the item should have been physically thrown");
                Assert.That(HasCopy(), Is.False,
                    "a physical throw must not create a ClientsideClone");
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.True,
                    "a physical throw must not hide the real item");
            });
        });

        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            var itemPos = transform.GetWorldPosition(item);
            var playerPos = transform.GetWorldPosition(player);
            Assert.That((itemPos - playerPos).Length(), Is.GreaterThan(0.2f),
                "the thrown item should be moved by standard physics");
        });
    }

    [Test]
    public async Task ExtractionFromWornBackpackKeepsCopy()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;

            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(player, "back", out var backUid), Is.True,
                "the test player should have a worn backpack");
            backpack = backUid!.Value;
            Assert.That(SEntMan.HasComponent<StorageComponent>(backpack), Is.True);

            item = SSpawnAtPosition("Crowbar", coords);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, item, out _, storageComp: SComp<StorageComponent>(backpack)), Is.True);
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        EntityUid copy = default;
        for (var i = 0; i < 20 && copy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    copy = found;
            });
        }

        Assert.That(copy, Is.Not.EqualTo(default(EntityUid)), "the extraction copy was not found");

        var duration = 0d;
        await Client.WaitAssertion(() =>
        {
            duration = GetAnimation(copy).Length.TotalSeconds;
        });

        var survived = 0;
        var expected = Math.Max(1, (int) Math.Ceiling(duration * 0.75f * 30f));
        for (var tick = 0; tick < expected; tick++)
        {
            await RunTicksSync(1);
            var alive = false;
            await Client.WaitAssertion(() =>
            {
                alive = FindCopy(out var current) && current == copy;
            });

            if (!alive)
                break;

            survived++;
        }

        Assert.That(survived, Is.GreaterThanOrEqualTo(expected),
            $"the extraction copy was interrupted after {survived}/{expected} ticks");

        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(HasCopy(), Is.False);
                Assert.That(CComp<SpriteComponent>(ToClientUid(item)).Visible, Is.True,
                    "the extracted item must still be visible in the hand");
            });
        });
    }

    [Test]
    public async Task ExtractionSurvivesSourceContainerChurn()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(player, "back", out var backUid), Is.True);
            backpack = backUid!.Value;
            item = SSpawnAtPosition("Crowbar", SComp<TransformComponent>(player).Coordinates);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, item, out _, storageComp: SComp<StorageComponent>(backpack)), Is.True);
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        EntityUid copy = default;
        for (var i = 0; i < 20 && copy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    copy = found;
            });
        }

        Assert.That(copy, Is.Not.EqualTo(default(EntityUid)), "the extraction copy was not found");

        // Putting the item back into its source container and taking it out again is exactly the
        // container churn that reconciliation can produce. It must not kill the visible copy.
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(
                item, SComp<StorageComponent>(backpack).Container), Is.True);
        });
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopy(out var current) && current == copy, Is.True,
                "inserting the item back into its source canceled the extraction copy");
        });

        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var coords = SComp<TransformComponent>(player).Coordinates;
            Assert.That(containers.Remove(item, SComp<StorageComponent>(backpack).Container, destination: coords), Is.True);
        });
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopy(out var current) && current == copy, Is.True,
                "removing the item from its source canceled the extraction copy");
        });

        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(HasCopy(), Is.False);
                Assert.That(CComp<SpriteComponent>(ToClientUid(item)).Visible, Is.True);
            });
        });
    }

    [Test]
    public async Task ExternalContainerTargetsSourceSide()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;
            backpack = SSpawnAtPosition("ClothingBackpack", coords.Offset(new Vector2(1f, 0f)));
            item = SSpawnAtPosition("Crowbar", coords.Offset(new Vector2(1f, 0f)));

            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, item, out _, storageComp: SComp<StorageComponent>(backpack)), Is.True);

            // The container is east of the player, but the player faces west. The extraction target
            // must still be on the side facing the container, not follow the receiving hand.
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(player, Angle.FromDegrees(180));
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        EntityUid copy = default;
        for (var i = 0; i < 20 && copy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    copy = found;
            });
        }

        Assert.That(copy, Is.Not.EqualTo(default(EntityUid)), "the external extraction copy was not found");

        await Client.WaitAssertion(() =>
        {
            var target = GetFinalLocalPosition(copy);
            var playerLocal = CComp<TransformComponent>(ToClientUid(player)).LocalPosition;
            Assert.That(target.X, Is.GreaterThan(playerLocal.X + 0.1f),
                "the external target must be on the side of the container, not the facing side");
        });

        await RunTicksSync(20);
    }

    [Test]
    public async Task WornStorageTargetUsesReceivingHandAndFacing()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;
        string left = string.Empty;
        string right = string.Empty;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(player, "back", out var backUid), Is.True);
            backpack = backUid!.Value;

            var hands = SComp<HandsComponent>(player);
            left = hands.Hands.First(kv => kv.Value.Location == HandLocation.Left).Key;
            right = hands.Hands.First(kv => kv.Value.Location == HandLocation.Right).Key;

            item = SSpawnAtPosition("Crowbar", SComp<TransformComponent>(player).Coordinates);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, item, out _, storageComp: SComp<StorageComponent>(backpack)), Is.True);

            // East + left hand: the left-hand target is on the positive local Y side.
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(player, Angle.Zero);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, left), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopy(out var copy), Is.True, "the left-hand extraction copy was not found");
            var target = GetFinalLocalPosition(copy);
            var playerLocal = CComp<TransformComponent>(ToClientUid(player)).LocalPosition;
            Assert.That(target.Y, Is.GreaterThan(playerLocal.Y + 0.05f),
                "the left-hand target must be on the left side of the body");
        });

        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(
                item, SComp<StorageComponent>(backpack).Container), Is.True);
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(player, Angle.FromDegrees(180));
        });
        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, right), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindCopy(out var copy), Is.True, "the right-hand extraction copy was not found");
            var target = GetFinalLocalPosition(copy);
            var playerLocal = CComp<TransformComponent>(ToClientUid(player)).LocalPosition;
            Assert.That(target.Y, Is.GreaterThan(playerLocal.Y + 0.05f),
                "the right hand must rotate with the character's west-facing body");
        });

        await RunTicksSync(20);
    }

    [Test]
    public async Task WornBeltAndPocketExtractionAnimates()
    {
        await CreateTestMap();

        EntityUid beltItem = default;
        EntityUid belt = default;
        EntityUid pocketItem = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var inventory = SEntMan.System<InventorySystem>();
            var coords = SComp<TransformComponent>(player).Coordinates;

            if (!inventory.TryGetSlotEntity(player, "belt", out var beltUid)
                || !SEntMan.HasComponent<StorageComponent>(beltUid))
            {
                var containerSystem = SEntMan.System<SharedContainerSystem>();
                if (beltUid is { } oldBelt)
                {
                    // The round-start finalizer may have placed the PDA in the belt. Remove it
                    // without the inventory UI extraction path so it cannot leave an animation
                    // copy behind before the test starts.
                    Assert.That(containerSystem.TryGetContainingContainer((oldBelt, null), out var oldBeltContainer), Is.True);
                    Assert.That(containerSystem.Remove(oldBelt, oldBeltContainer!, reparent: true), Is.True);
                }

                belt = SSpawnAtPosition("ClothingBeltUtility", coords);
                Assert.That(inventory.TryEquip(player, belt, "belt", silent: true, force: true), Is.True,
                    "the test belt could not be equipped");
            }
            else
            {
                belt = beltUid!.Value;
            }

            beltItem = SSpawnAtPosition("Crowbar", coords);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                belt, beltItem, out _, storageComp: SComp<StorageComponent>(belt)), Is.True);

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, beltItem, hands.ActiveHandId!), Is.True);
        });

        EntityUid beltCopy = default;
        for (var i = 0; i < 20 && beltCopy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    beltCopy = found;
            });
        }

        Assert.That(beltCopy, Is.Not.EqualTo(default(EntityUid)), "the belt extraction copy was not found");
        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var containers = SEntMan.System<SharedContainerSystem>();
            var coords = SComp<TransformComponent>(player).Coordinates;

            // Free the hand that received the belt item, then move the item that was in the pocket.
            Assert.That(containers.Insert(beltItem, SComp<StorageComponent>(belt).Container), Is.True);
            pocketItem = SSpawnAtPosition("Pen", coords);
            Assert.That(inventory.TryEquip(player, pocketItem, "pocket1", silent: true, force: true), Is.True,
                "the test pen could not be put in a pocket");

            // The inventory UI path first unequips the pocket item to the world and then lets the
            // hands system pick it up. Mirror that instead of calling TryPickup on a contained item.
            Assert.That(inventory.TryUnequip(player, "pocket1", out var removed), Is.True);
            Assert.That(removed, Is.Not.Null);
            SEntMan.System<SharedHandsSystem>().PickupOrDrop(player, removed!.Value);

            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(player, removed.Value), Is.True);
        });

        EntityUid pocketCopy = default;
        for (var i = 0; i < 20 && pocketCopy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    pocketCopy = found;
            });
        }

        Assert.That(pocketCopy, Is.Not.EqualTo(default(EntityUid)), "the pocket extraction copy was not found");
        await RunTicksSync(20);
    }

    [Test]
    public async Task ExtractionCopyDoesNotJumpWhenCharacterTurns()
    {
        await CreateTestMap();

        EntityUid item = default;
        EntityUid backpack = default;
        EntityUid player = default;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(player, "back", out var backUid), Is.True);
            backpack = backUid!.Value;
            item = SSpawnAtPosition("Crowbar", SComp<TransformComponent>(player).Coordinates);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, item, out _, storageComp: SComp<StorageComponent>(backpack)), Is.True);
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        EntityUid copy = default;
        for (var i = 0; i < 20 && copy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    copy = found;
            });
        }

        Assert.That(copy, Is.Not.EqualTo(default(EntityUid)), "the extraction copy was not found");

        Vector2 target = default;
        await Client.WaitAssertion(() => target = GetFinalLocalPosition(copy));

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(player, Angle.FromDegrees(180));
        });
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(FindCopy(out var current) && current == copy, Is.True,
                    "turning the character must not cancel or restart the extraction copy");
                Assert.That(GetFinalLocalPosition(copy), Is.EqualTo(target),
                    "turning the character must not recalculate the running copy's target");
            });
        });

        await RunTicksSync(20);
        await Client.WaitAssertion(() => Assert.That(HasCopy(), Is.False));
    }

    [Test]
    public async Task DropArcProgressIsContinuous()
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
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            var target = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(2f, 0f));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });

        EntityUid copy = default;
        for (var i = 0; i < 10 && copy == default; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (FindCopy(out var found))
                    copy = found;
            });
        }

        Assert.That(copy, Is.Not.EqualTo(default(EntityUid)), "the drop copy was not found");

        await Client.WaitAssertion(() =>
        {
            var animation = GetAnimation(copy);
            var track = animation.AnimationTracks
                .OfType<AnimationTrackComponentProperty>()
                .Single(t => t.ComponentType == typeof(TransformComponent)
                             && t.Property == nameof(TransformComponent.LocalPosition));

            foreach (var dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f })
            {
                var dummy = CEntMan.Spawn("Crowbar");
                var keyFrame = -1;
                var trackTime = 0f;
                var elapsed = 0f;
                var times = new List<float>();
                var xs = new List<float>();

                while (elapsed <= animation.Length.TotalSeconds + 0.0001f)
                {
                    (keyFrame, trackTime) = track.AdvancePlayback(dummy, keyFrame, trackTime, dt);
                    elapsed += dt;
                    times.Add(elapsed);
                    xs.Add(CComp<TransformComponent>(dummy).LocalPosition.X);
                }

                var total = animation.Length.TotalSeconds;
                var speed = new List<float>();
                for (var i = 1; i < xs.Count; i++)
                    speed.Add((xs[i] - xs[i - 1]) / dt);

                var mid = new List<float>();
                for (var i = 0; i < speed.Count; i++)
                {
                    if (times[i + 1] > total * 0.2f && times[i + 1] < total * 0.8f)
                        mid.Add(speed[i]);
                }

                var average = mid.Average();
                var minMid = mid.Min();
                TestContext.Progress.WriteLine(
                    $"arc dt={dt:F4} avg={average:F3} minMid={minMid:F3} samples={string.Join(',', speed.Select(v => v.ToString("F2")))}");

                Assert.That(minMid, Is.GreaterThan(average * 0.8f),
                    $"the copy must keep a uniform speed through the arc midpoint at dt={dt}");

                CEntMan.DeleteEntity(dummy);
            }
        });

        await RunTicksSync(20);
    }

    private AnimationClip GetAnimation(EntityUid copy)
    {
        var player = CComp<AnimationPlayerComponent>(copy);
        var field = typeof(AnimationPlayerComponent).GetField(
            "PlayingAnimations",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, "AnimationPlayerComponent.PlayingAnimations changed");

        var playing = (IDictionary) field!.GetValue(player)!;
        foreach (var playback in playing.Values)
        {
            var animationField = playback.GetType().GetField(
                "Animation",
                BindingFlags.Instance | BindingFlags.Public);
            Assert.That(animationField, Is.Not.Null, "AnimationPlayback.Animation changed");
            return (AnimationClip) animationField!.GetValue(playback)!;
        }

        throw new InvalidOperationException("the copy has no playing animation");
    }

    private Vector2 GetFinalLocalPosition(EntityUid copy)
    {
        var animation = GetAnimation(copy);
        var track = animation.AnimationTracks
            .OfType<AnimationTrackComponentProperty>()
            .Single(t => t.ComponentType == typeof(TransformComponent)
                         && t.Property == nameof(TransformComponent.LocalPosition));
        return (Vector2) track.KeyFrames[^1].Value;
    }

    [Test]
    public async Task InputDropHidesBeforeDestinationAndStaysHidden()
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
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        await RunTicksSync(20);

        await Client.WaitPost(() =>
        {
            Assert.That(Client.Session, Is.Not.Null, "the test client must have a local session");
            Assert.That(Client.Resolve<IClientGameStateManager>().IsPredictionEnabled, Is.True, "prediction must be enabled");
            var clientPlayer = ToClientUid(player);
            var input = CEntMan.System<InputSystem>();
            var functionId = Client.Resolve<IInputManager>().NetworkBindMap.KeyFunctionID(ContentKeyFunctions.Drop);
            var target = CComp<TransformComponent>(clientPlayer).Coordinates.Offset(new Vector2(1f, 0f));
            var msg = new ClientFullInputCmdMessage(
                Client.Timing.CurTick,
                0,
                functionId,
                target,
                default,
                BoundKeyState.Down,
                EntityUid.Invalid);

            Assert.That(input.HandleInputCommand(Client.Session, ContentKeyFunctions.Drop, msg), Is.False);
        });

        // Let the prediction tick that carries the drop run. The authoritative item may transiently
        // be back in its source hand while the prediction is reconciled, but it must stay hidden and
        // the copy must already be flying.
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.False,
                    "the item must be hidden while the local drop copy flies");
                Assert.That(FindCopyOfDepth(out _), Is.True,
                    "the local drop must start the copy together with the predicted move");
            });
        });

        // It must stay hidden until the copy finishes. A temporary rollback or a late server event
        // must not reveal the item at the destination first.
        var copySeen = false;
        var finished = false;
        EntityUid? copyUid = null;
        for (var tick = 0; tick < 40 && !finished; tick++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                var visible = CComp<SpriteComponent>(ToClientUid(item)).Visible;
                if (FindCopy(out var currentCopy))
                {
                    copySeen = true;
                    copyUid ??= currentCopy;
                    Assert.That(currentCopy, Is.EqualTo(copyUid),
                        $"tick {tick}: the local copy must not restart when the server event arrives");
                    Assert.That(visible, Is.False, $"tick {tick}: the item became visible while the copy was flying");
                }
                else if (copySeen)
                {
                    finished = true;
                    Assert.That(visible, Is.True, "the item should be visible after the copy finishes");
                }
            });
        }

        Assert.That(copySeen, Is.True, "the drop copy should have been seen");
        Assert.That(finished, Is.True, "the transition should have finished");
    }

    [Test]
    public async Task ReconciliationInsertDoesNotRevealDrop()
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
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });

        await RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            var target = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item, target), Is.True);
        });
        await RunTicksSync(6);

        // Reconciliation can insert the item back into its source hand after the drop was predicted.
        // That must not cancel the copy or reveal the authoritative item.
        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var hands = SComp<HandsComponent>(player);
            Assert.That(containers.TryGetContainer(player, hands.ActiveHandId!, out var handContainer), Is.True);
            Assert.That(containers.Insert(item, handContainer!), Is.True);
        });
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClientUid(item);
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(clientItem).Visible, Is.False,
                    "a reconciliation insert must not reveal the item early");
                Assert.That(FindCopyOfDepth(out _), Is.True,
                    "the copy must survive the reconciliation insert");
            });
        });

        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(CComp<SpriteComponent>(ToClientUid(item)).Visible, Is.True,
                    "the item should be revealed after the copy finishes");
                Assert.That(HasCopy(), Is.False);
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
