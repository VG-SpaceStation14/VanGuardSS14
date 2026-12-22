#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Animations;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Disposal.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Client.Animations;
using AnimationClip = Robust.Client.Animations.Animation;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

/// <summary>
/// Verifies that an item inserted into a stationary container flies to the container and not to a
/// point that follows the character. The test drives the real insertion paths and reads the
/// destination from the playing client animation, while moving and turning the character during
/// the flight.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ItemInsertionDestinationDriftTest : GameTest
{
    private const float MovePerTick = 0.2f;
    private static readonly Angle RotatePerTick = Angle.FromDegrees(12);

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [TestCase(0f, 0f, false, TestName = "DisposalStationary")]
    [TestCase(1f, 0f, false, TestName = "DisposalMovingRight")]
    [TestCase(-1f, 0f, false, TestName = "DisposalMovingLeft")]
    [TestCase(0f, 1f, false, TestName = "DisposalMovingUp")]
    [TestCase(1f, -1f, false, TestName = "DisposalMovingDiagonalDownRight")]
    [TestCase(1f, 0f, true, TestName = "DisposalMovingAndTurning")]
    public async Task DisposalInsertionDestinationDoesNotFollowTheCharacter(float x, float y, bool rotate)
    {
        await AssertInsertionDestinationDoesNotFollowTheCharacter(
            InsertionPath.DisposalUnit,
            new Vector2(x, y),
            rotate);
    }

    [TestCase(0f, 0f, false, TestName = "StorageStationary")]
    [TestCase(1f, 0f, false, TestName = "StorageMovingRight")]
    [TestCase(-1f, 0f, false, TestName = "StorageMovingLeft")]
    [TestCase(0f, 1f, false, TestName = "StorageMovingUp")]
    [TestCase(1f, -1f, false, TestName = "StorageMovingDiagonalDownRight")]
    [TestCase(1f, 0f, true, TestName = "StorageMovingAndTurning")]
    public async Task StorageInsertionDestinationDoesNotFollowTheCharacter(float x, float y, bool rotate)
    {
        await AssertInsertionDestinationDoesNotFollowTheCharacter(
            InsertionPath.Storage,
            new Vector2(x, y),
            rotate);
    }

    [Test]
    public async Task DropDestinationStillDoesNotFollowTheCharacter()
    {
        await CreateTestMap();

        EntityUid player = default;
        EntityUid item = default;
        var dropDestination = Vector2.Zero;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var playerXform = SComp<TransformComponent>(player);
            item = SSpawnAtPosition("Crowbar", playerXform.Coordinates.Offset(new Vector2(0.5f, 0f)));

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);

            // Let the pickup transition finish before starting the drop transition under test.
        });
        await RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(player, item), Is.True);
            dropDestination = SEntMan.System<SharedTransformSystem>().GetWorldPosition(item);
        });

        var (seenCopy, targets, _) = await RunAnimatedMove(player, new Vector2(1f, 0f), rotate: true);
        Assert.That(seenCopy, Is.True, "the Q drop did not create an animation copy");

        var worst = targets.Max(target => Vector2.Distance(target, dropDestination));
        Assert.That(worst, Is.LessThan(0.01f),
            $"the Q drop destination moved with the character: worst drift={worst}, destination={dropDestination}, targets={string.Join(", ", targets)}");
    }

    private async Task AssertInsertionDestinationDoesNotFollowTheCharacter(
        InsertionPath path,
        Vector2 direction,
        bool rotate)
    {
        await CreateTestMap();

        EntityUid player = default;
        EntityUid item = default;
        EntityUid container = default;
        var sourceWorld = Vector2.Zero;
        var containerWorld = Vector2.Zero;

        await Server.WaitPost(() =>
        {
            player = ServerSession!.AttachedEntity!.Value;
            var transform = SEntMan.System<SharedTransformSystem>();
            var playerCoords = SComp<TransformComponent>(player).Coordinates;

            item = SSpawnAtPosition("Crowbar", playerCoords.Offset(new Vector2(0.5f, 0f)));
            container = SSpawnAtPosition(
                path == InsertionPath.DisposalUnit ? "DisposalUnit" : "ClothingBackpack",
                playerCoords.Offset(new Vector2(1f, 0f)));
            transform.AnchorEntity(container);

            var hands = SComp<HandsComponent>(player);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(player, item, hands.ActiveHandId!), Is.True);
        });
        await RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            sourceWorld = transform.GetWorldPosition(item);
            containerWorld = transform.GetWorldPosition(container);

            var hands = SEntMan.System<SharedHandsSystem>();
            if (path == InsertionPath.DisposalUnit)
            {
                var disposal = SComp<DisposalUnitComponent>(container);
                Assert.That(disposal.Container, Is.Not.Null, "the disposal unit has no container");
                Assert.That(hands.TryDropIntoContainer(player, item, disposal.Container!, checkActionBlocker: false), Is.True,
                    "the held item could not be inserted into the disposal unit");
            }
            else
            {
                Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                    container,
                    item,
                    out _,
                    user: player,
                    storageComp: SComp<StorageComponent>(container)), Is.True,
                    "the held item could not be inserted into the storage");
            }
        });

        var (seenCopy, targets, samples) = await RunAnimatedMove(player, direction, rotate);
        Assert.That(seenCopy, Is.True, "the insertion did not create an animation copy");

        var worstTarget = targets.Max(target => Vector2.Distance(target, containerWorld));
        Assert.That(worstTarget, Is.LessThan(0.01f),
            $"{path}: the destination drifted away from the container: worst={worstTarget}, container={containerWorld}, targets={string.Join(", ", targets)}");

        var worstLine = samples.Max(sample => DistanceToSegment(sample, sourceWorld, containerWorld));
        Assert.That(worstLine, Is.LessThan(0.03f),
            $"{path}: the copy left the straight path between the item and the container: worst={worstLine}, source={sourceWorld}, container={containerWorld}, samples={string.Join(", ", samples)}");
    }

    /// <summary>
    /// Runs the client animation while the character moves and optionally turns. For every tick
    /// with a copy alive it records the copy's world position and the world-space destination that
    /// the currently playing animation will reach. The destination is read from the animation track
    /// and the copy's live parent, so it reflects the real position the copy would land at rather
    /// than a coordinate hard-coded by the test.
    /// </summary>
    private async Task<(bool SeenCopy, List<Vector2> Targets, List<Vector2> Samples)> RunAnimatedMove(
        EntityUid player,
        Vector2 direction,
        bool rotate)
    {
        var seenCopy = false;
        var targets = new List<Vector2>();
        var samples = new List<Vector2>();
        var step = direction * MovePerTick;

        for (var tick = 0; tick < 30; tick++)
        {
            var moving = step != Vector2.Zero || rotate;
            await Server.WaitPost(() =>
            {
                if (!moving)
                    return;

                var transform = SEntMan.System<SharedTransformSystem>();
                var xform = SComp<TransformComponent>(player);
                if (step != Vector2.Zero)
                    transform.SetLocalPosition(player, xform.LocalPosition + step);
                if (rotate)
                    transform.SetLocalRotation(player, xform.LocalRotation + RotatePerTick);
            });

            await RunTicksSync(1);

            var found = false;
            await Client.WaitAssertion(() =>
            {
                if (!FindCopy(out var copy))
                    return;

                found = true;
                samples.Add(CEntMan.System<SharedTransformSystem>().GetWorldPosition(copy));
                targets.Add(GetAnimationTargetWorld(copy));
            });

            if (found)
                seenCopy = true;
            else if (seenCopy)
                break;
        }

        return (seenCopy, targets, samples);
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

    private Vector2 GetAnimationTargetWorld(EntityUid copy)
    {
        var xform = CComp<TransformComponent>(copy);
        var finalLocal = GetFinalLocalPosition(copy);
        var transform = CEntMan.System<SharedTransformSystem>();
        return Vector2.Transform(finalLocal, transform.GetWorldMatrix(xform.ParentUid));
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

    private AnimationClip GetAnimation(EntityUid copy)
    {
        var player = CEntMan.GetComponent<AnimationPlayerComponent>(copy);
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

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lengthSquared = ab.LengthSquared();
        if (lengthSquared <= 0.0001f)
            return Vector2.Distance(point, a);

        var t = Math.Clamp(Vector2.Dot(point - a, ab) / lengthSquared, 0f, 1f);
        return Vector2.Distance(point, a + ab * t);
    }

    private enum InsertionPath
    {
        DisposalUnit,
        Storage,
    }
}
