#nullable enable
using System.Numerics;
using Content.Client._VanGuard.Animation.Storage;
using Content.Client.Lock.Visualizers;
using Content.Client.Storage.Visualizers;
using Content.Server.Storage.EntitySystems;
using Content.Shared._VanGuard.Animation.Storage;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

/// <summary>
/// Covers the hand-off between the static door layer and the animated overlay, plus the overlay lifetime.
/// </summary>
[TestFixture]
public sealed class ClosetDoorAnimationLifecycleTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [Test]
    public async Task FirstOpeningFrameIsAtomic()
    {
        var closet = await SpawnCloset();
        await Server.WaitPost(() => OpenStorage(closet));

        var found = false;
        for (var i = 0; i < 10 && !found; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (!FindOverlay(out var overlay))
                    return;

                found = true;
                var clientCloset = ToClientUid(closet);
                var sprite = CComp<SpriteComponent>(clientCloset);
                var overlaySprite = CComp<SpriteComponent>(overlay);
                var staticDoor = sprite[(int) StorageVisualLayers.Door];

                Assert.Multiple(() =>
                {
                    Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                        "the static door must already be hidden on the first overlay frame");
                    Assert.That(overlaySprite.Visible, Is.True, "the overlay must be visible");
                    Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                        (overlay, overlaySprite), 0, out var layer, false), Is.True);
                    Assert.That(layer!.LocalMatrix.M11, Is.EqualTo(1f).Within(0.01f),
                        "the first frame must be the closed pose");
                    Assert.That(layer.LocalMatrix.M12, Is.EqualTo(0f).Within(0.01f),
                        "the first frame must be unsheared");
                    Assert.That(layer.LocalMatrix.M31, Is.EqualTo(0f).Within(0.001f));
                    Assert.That(layer.LocalMatrix.M32, Is.EqualTo(0f).Within(0.001f));
                });
            });
        }

        Assert.That(found, Is.True, "the overlay did not appear after opening");

        await RunTicksSync(1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(FindOverlay(out var overlay), Is.True);
            var overlaySprite = CComp<SpriteComponent>(overlay);
            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                (overlay, overlaySprite), 0, out var layer, false), Is.True);
            Assert.That(layer!.LocalMatrix.M12, Is.LessThan(0f),
                "the swing should advance after the first frame");
        });

        // Let the swing finish so the test does not hand a pair with a live client-side overlay back to the pool.
        await RunTicksSync(30);
    }

    [Test]
    public async Task StaticDoorDoesNotReappearWhenAppearanceUpdates()
    {
        var closet = await SpawnCloset();
        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(3);

        await Client.WaitAssertion(() => Assert.That(FindOverlay(out _), Is.True, "overlay should exist"));

        // Force the storage visualizer to run again while the swing is still in progress. This is what any
        // appearance update (painting, PVS re-entry, ...) does, and it sets the static door visible again.
        await Client.WaitPost(() =>
        {
            var clientCloset = ToClientUid(closet);
            var appearance = CComp<AppearanceComponent>(clientCloset);
            CEntMan.System<AppearanceSystem>().QueueUpdate(clientCloset, appearance);
        });
        await RunTicksSync(1);

        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(closet));
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                    "the static door must stay hidden after an appearance update");
                Assert.That(FindOverlay(out _), Is.True, "the overlay must still be alive");
            });
        });

        await RunTicksSync(30);
    }

    [Test]
    public async Task SwingRestoresStaticDoorAndAllowsReopen()
    {
        var closet = await SpawnCloset();
        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            var visuals = CComp<EntityStorageVisualsComponent>(clientCloset);
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False, "the overlay should be gone after the swing");
                Assert.That(staticDoor.Visible, Is.True, "the static open door should be visible");
                Assert.That(staticDoor.Color.A, Is.GreaterThan(0f), "the static door alpha should be restored");
                Assert.That(staticDoor.RsiState.Name, Is.EqualTo(visuals.StateDoorOpen));
            });
        });

        await Server.WaitPost(() => CloseStorage(closet));
        await RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            var visuals = CComp<EntityStorageVisualsComponent>(clientCloset);
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False, "the overlay should be gone after the swing");
                Assert.That(staticDoor.Visible, Is.True, "the static closed door should be visible");
                Assert.That(staticDoor.Color.A, Is.GreaterThan(0f), "the static door alpha should be restored");
                Assert.That(staticDoor.RsiState.Name, Is.EqualTo(visuals.StateDoorClosed));
            });
        });

        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(3);
        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(closet));
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.True, "reopening after a full close must animate again");
                Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                    "the static door must be hidden during the reopen");
            });
        });
    }

    [Test]
    public async Task RapidToggleKeepsOneOverlayAndStaticDoorHidden()
    {
        var closet = await SpawnCloset();

        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(2);
        await Server.WaitPost(() => CloseStorage(closet));
        await RunTicksSync(2);
        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            var staticDoor = sprite[(int) StorageVisualLayers.Door];

            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out var first), Is.True);
                Assert.That(FindOverlay(out var second), Is.True);
                Assert.That(first, Is.EqualTo(second), "rapid toggling must not leave two overlays");
                Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                    "the static door must stay hidden across a rapid toggle");
            });
        });

        await RunTicksSync(30);
        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(closet));
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False);
                Assert.That(staticDoor.Visible, Is.True);
                Assert.That(staticDoor.Color.A, Is.GreaterThan(0f));
            });
        });
    }

    [Test]
    public async Task OverlayIsCleanedUpWhenClosetIsDeleted()
    {
        var closet = await SpawnCloset();
        await Server.WaitPost(() => OpenStorage(closet));
        await RunTicksSync(3);
        await Client.WaitAssertion(() => Assert.That(FindOverlay(out _), Is.True, "overlay should exist"));

        await Server.WaitPost(() => SEntMan.DeleteEntity(closet));
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
            Assert.That(FindOverlay(out _), Is.False, "the overlay must not outlive its closet"));
    }

    [Test]
    public async Task FrontAndBackDoorStatesShareTheSameCanvas()
    {
        var closet = await SpawnCloset();

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            var visuals = CComp<EntityStorageVisualsComponent>(clientCloset);
            var doorComponent = CComp<ClosetDoorAnimationComponent>(clientCloset);

            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                (clientCloset, sprite), (int) StorageVisualLayers.Door, out var doorLayer, false), Is.True);
            var rsi = doorLayer!.RSI ?? sprite.BaseRSI;
            Assert.That(rsi, Is.Not.Null);

            var backState = doorComponent.StateDoorBack;
            if (backState == null && visuals.StateBaseClosed != null)
                backState = $"{visuals.StateBaseClosed}_back";
            if (backState == null || !rsi!.TryGetState(backState, out _))
                backState = "generic_back";

            Assert.That(rsi!.TryGetState(visuals.StateDoorClosed!, out var front), Is.True);
            Assert.That(rsi.TryGetState(backState, out var back), Is.True);
            Assert.That(back!.Size, Is.EqualTo(front!.Size),
                "the front and back door states must share a canvas or the 90 degree switch would jump");
        });
    }

    [Test]
    public async Task LockOverlayFollowsDoorFrontOnly()
    {
        var closet = await SpawnCloset("LockerMedical");

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                (clientCloset, sprite), LockVisualLayers.Lock, out var lockLayer, false), Is.True,
                "the locker should have a lock layer");
            Assert.That(lockLayer!.Visible, Is.True, "the lock layer should start visible on the closed locker");
        });

        await Server.WaitPost(() => OpenStorage(closet));
        await AssertLockFollowsSwing(closet);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                (clientCloset, sprite), LockVisualLayers.Lock, out var staticLock, false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(staticLock!.Visible, Is.False,
                    "the static lock should be hidden while the locker is open");
                Assert.That(FindOverlay(out _), Is.False, "the overlay should be gone after the swing");
            });
        });

        await Server.WaitPost(() => CloseStorage(closet));
        await AssertLockFollowsSwing(closet);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);
            Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                (clientCloset, sprite), LockVisualLayers.Lock, out var staticLock, false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(staticLock!.Visible, Is.True,
                    "the static lock should be visible again when the locker is closed");
                Assert.That(FindOverlay(out _), Is.False, "the overlay should be gone after the swing");
            });
        });
    }

    private async Task AssertLockFollowsSwing(EntityUid closet)
    {
        var sawOverlay = false;
        var sawFront = false;
        var sawBack = false;

        for (var i = 0; i < 20; i++)
        {
            await RunTicksSync(1);
            var hasOverlay = false;

            await Client.WaitAssertion(() =>
            {
                hasOverlay = FindOverlay(out var overlay);
                if (!hasOverlay)
                    return;

                var clientCloset = ToClientUid(closet);
                var sprite = CComp<SpriteComponent>(clientCloset);
                var visuals = CComp<EntityStorageVisualsComponent>(clientCloset);
                var spriteSystem = CEntMan.System<SpriteSystem>();
                var overlaySprite = CComp<SpriteComponent>(overlay);

                Assert.That(spriteSystem.TryGetLayer(
                    (clientCloset, sprite), LockVisualLayers.Lock, out var staticLock, false), Is.True);
                Assert.That(spriteSystem.TryGetLayer(
                    (overlay, overlaySprite), 0, out var doorLayer, false), Is.True);
                Assert.That(spriteSystem.TryGetLayer(
                    (overlay, overlaySprite), 1, out var lockLayer, false), Is.True,
                    "the overlay should have a lock layer");

                var front = doorLayer!.State.Name == visuals.StateDoorClosed;

                Assert.Multiple(() =>
                {
                    Assert.That(staticLock!.Visible, Is.False,
                        "the static lock layer must be hidden while the overlay animates");
                    Assert.That(lockLayer!.Visible, Is.EqualTo(front),
                        "the lock overlay must be visible only while the door's front is shown");
                    Assert.That(lockLayer.State.Name, Is.EqualTo(staticLock.State.Name),
                        "the lock overlay must use the locker's current lock state");
                    Assert.That(lockLayer.ShaderPrototype, Is.EqualTo(staticLock.ShaderPrototype),
                        "the lock overlay must keep the lock's unshaded shader");
                    Assert.That(lockLayer.Color, Is.EqualTo(staticLock.Color));
                    Assert.That(lockLayer.LocalMatrix.M11, Is.EqualTo(doorLayer.LocalMatrix.M11).Within(0.001f));
                    Assert.That(lockLayer.LocalMatrix.M12, Is.EqualTo(doorLayer.LocalMatrix.M12).Within(0.001f));
                    Assert.That(lockLayer.LocalMatrix.M21, Is.EqualTo(doorLayer.LocalMatrix.M21).Within(0.001f));
                    Assert.That(lockLayer.LocalMatrix.M22, Is.EqualTo(doorLayer.LocalMatrix.M22).Within(0.001f));
                    Assert.That(lockLayer.LocalMatrix.M31, Is.EqualTo(doorLayer.LocalMatrix.M31).Within(0.001f));
                    Assert.That(lockLayer.LocalMatrix.M32, Is.EqualTo(doorLayer.LocalMatrix.M32).Within(0.001f));
                });

                if (front)
                    sawFront = true;
                else
                    sawBack = true;
            });

            if (hasOverlay)
                sawOverlay = true;
            else if (sawOverlay)
                break;
        }

        Assert.Multiple(() =>
        {
            Assert.That(sawOverlay, Is.True, "the door overlay did not appear");
            Assert.That(sawFront, Is.True, "the swing never showed the front of the door");
            Assert.That(sawBack, Is.True, "the swing never showed the back of the door");
        });
    }

    private async Task<EntityUid> SpawnCloset(string prototype = "ClosetEmergency")
    {
        await CreateTestMap();

        EntityUid closet = default;
        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition(
                prototype,
                SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));
        });

        await RunTicksSync(5);
        return closet;
    }

    private void OpenStorage(EntityUid closet)
    {
        var storage = SComp<EntityStorageComponent>(closet);
        SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
    }

    private void CloseStorage(EntityUid closet)
    {
        var storage = SComp<EntityStorageComponent>(closet);
        SEntMan.System<EntityStorageSystem>().CloseStorage((closet, storage));
    }

    private bool FindOverlay(out EntityUid overlay)
    {
        var query = CEntMan.EntityQueryEnumerator<ClosetDoorOverlayComponent>();
        if (query.MoveNext(out overlay, out _))
            return true;

        overlay = default;
        return false;
    }
}

/// <summary>
/// Pure tests for the absolute-time math used by <see cref="ClosetDoorAnimationSystem"/>.
/// </summary>
[TestFixture]
public sealed class ClosetDoorAnimationTimingTest
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(5);

    [Test]
    public void ProgressDependsOnlyOnAbsoluteTime()
    {
        const float duration = 0.2f;

        Assert.Multiple(() =>
        {
            Assert.That(ClosetDoorAnimationSystem.ComputeProgress(duration, Start, Start), Is.EqualTo(0f));
            Assert.That(ClosetDoorAnimationSystem.ComputeProgress(
                duration, Start, Start + TimeSpan.FromMilliseconds(100)), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(ClosetDoorAnimationSystem.ComputeProgress(
                duration, Start, Start + TimeSpan.FromMilliseconds(200)), Is.EqualTo(1f));
            Assert.That(ClosetDoorAnimationSystem.ComputeProgress(
                duration, Start, Start + TimeSpan.FromSeconds(10)), Is.EqualTo(1f));
            Assert.That(ClosetDoorAnimationSystem.ComputeProgress(
                duration, Start, Start - TimeSpan.FromSeconds(1)), Is.EqualTo(0f));
        });
    }

    [Test]
    public void AngleIsSmoothAndClamped()
    {
        const float duration = 0.2f;

        // The same absolute instant gives the same pose no matter how many frames were rendered before it.
        var sampleTime = Start + TimeSpan.FromMilliseconds(130);
        var sample = ClosetDoorAnimationSystem.ComputeAngle(0f, 140f, duration, Start, sampleTime);
        for (var i = 0; i < 20; i++)
        {
            Assert.That(
                ClosetDoorAnimationSystem.ComputeAngle(0f, 140f, duration, Start, sampleTime),
                Is.EqualTo(sample).Within(0.0001f));
        }

        // Monotonic for a monotonic time source.
        var previous = -1f;
        for (var ms = 0; ms <= 260; ms += 10)
        {
            var angle = ClosetDoorAnimationSystem.ComputeAngle(
                0f, 140f, duration, Start, Start + TimeSpan.FromMilliseconds(ms));
            Assert.That(angle, Is.GreaterThanOrEqualTo(previous));
            previous = angle;
        }

        Assert.That(ClosetDoorAnimationSystem.ComputeAngle(
            0f, 140f, duration, Start, Start + TimeSpan.FromSeconds(5)), Is.EqualTo(140f));
        Assert.That(ClosetDoorAnimationSystem.ComputeAngle(
            140f, 0f, duration, Start, Start + TimeSpan.FromSeconds(5)), Is.EqualTo(0f));
    }
}
