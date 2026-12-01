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
