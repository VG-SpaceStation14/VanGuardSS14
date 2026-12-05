#nullable enable
using System.Numerics;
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
                    Assert.That(layer!.LocalMatrix.M12, Is.LessThanOrEqualTo(0f),
                        "the first overlay frame must not swing backwards");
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
            Assert.That(back.Size, Is.EqualTo(front.Size),
                "the front and back door states must share a canvas or the 90 degree switch would jump");
        });
    }

    private async Task<EntityUid> SpawnCloset()
    {
        await CreateTestMap();

        EntityUid closet = default;
        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition(
                "ClosetEmergency",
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
