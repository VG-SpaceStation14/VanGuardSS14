#nullable enable
using System.Numerics;
using Content.Client.Storage.Visualizers;
using Content.Server.Storage.EntitySystems;
using Content.Shared._VanGuard.Animation.Storage;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.IntegrationTests.Fixtures;
using Robust.Client.GameObjects;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._VanGuard.Animation;

[TestFixture]
public sealed class ClosetDoorAnimationTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [Test]
    public async Task AnimatedClosetUsesDoorOverlayAndNoPulse()
    {
        await CreateTestMap();

        EntityUid closet = default;
        Vector2 originalScale = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition("ClosetTool", SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            originalScale = CComp<SpriteComponent>(ToClientUid(closet)).Scale;
        });

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            var sprite = CComp<SpriteComponent>(clientCloset);

            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out var overlay), Is.True, "the swinging door overlay should exist");
                var overlaySprite = CComp<SpriteComponent>(overlay);
                Assert.That(overlaySprite.DrawDepth, Is.EqualTo(sprite.DrawDepth),
                    "the animated door must draw at the closet's draw depth");
                Assert.That(overlaySprite.RenderOrder, Is.EqualTo(sprite.RenderOrder),
                    "the animated door must y-sort together with the closet");
                Assert.That(overlaySprite.DrawDepth, Is.LessThan((int) ContentDrawDepth.Mobs),
                    "the animated door must be drawn below mobs");

                // The overlay must take the same screen-space offset as the static door layer, not a
                // transform offset. A transform-local offset is rotated by the closet's (grid) rotation and
                // makes the door slide on rotated grids; the sprite offset is applied in NoRotation space for
                // both layers, which is the invariant that keeps them aligned at any world rotation.
                var overlayXform = CComp<TransformComponent>(overlay);
                Assert.That(overlayXform.LocalPosition, Is.EqualTo(Vector2.Zero),
                    "the overlay must not offset itself through the transform");
                Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                    (clientCloset, sprite), (int) StorageVisualLayers.Door, out var closetDoorLayer, false), Is.True);
                Assert.That(overlaySprite.Offset, Is.EqualTo(sprite.Offset + closetDoorLayer!.Offset),
                    "the overlay must use the static door's sprite/layer offset");
                Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                    (overlay, overlaySprite), 0, out var overlayLayer, false), Is.True);
                Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(
                    (overlay, overlaySprite), 1, out _, false), Is.False,
                    "closets without a lock layer should not get a lock overlay");
                Assert.That(overlayLayer!.LocalMatrix.M22, Is.EqualTo(1f).Within(0.001f),
                    "the door must keep its full height while X is squashed");
                Assert.That(overlayLayer.LocalMatrix.M21, Is.EqualTo(0f).Within(0.001f),
                    "the door must not be sheared horizontally");
                Assert.That(overlayLayer.LocalMatrix.M12, Is.LessThan(0f),
                    "the door must be sheared vertically while opening");
                var staticDoor = sprite[(int) StorageVisualLayers.Door];
                Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                    "the static door layer should be hidden while the overlay animates");
                Assert.That(sprite.Scale, Is.EqualTo(originalScale),
                    "the animated closet must not use the whole-sprite pulse");
                Assert.That(CEntMan.System<AnimationPlayerSystem>().HasRunningAnimation(
                    clientCloset, "vanguard-container-pop"), Is.False);
            });
        });

        await RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False, "the door overlay should be removed after the swing");
                var staticDoor = CComp<SpriteComponent>(clientCloset)[(int) StorageVisualLayers.Door];
                Assert.Multiple(() =>
                {
                    Assert.That(staticDoor.Visible, Is.True,
                        "the static open door should be visible after the swing");
                    Assert.That(staticDoor.Color.A, Is.GreaterThan(0f),
                        "the static door alpha should be restored after the swing");
                });
            });
        });

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().CloseStorage((closet, storage));
        });

        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var sprite = CComp<SpriteComponent>(ToClientUid(closet));
            var staticDoor = sprite[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.True, "closing should create a door overlay");
                Assert.That(staticDoor.Visible && staticDoor.Color.A > 0f, Is.False,
                    "the static door should be hidden during the closing swing");
            });
        });

        await RunTicksSync(30);
        await Client.WaitAssertion(() =>
        {
            var staticDoor = CComp<SpriteComponent>(ToClientUid(closet))[(int) StorageVisualLayers.Door];
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False);
                Assert.That(staticDoor.Visible, Is.True,
                    "the static closed door should be visible after the closing swing");
                Assert.That(staticDoor.Color.A, Is.GreaterThan(0f));
            });
        });
    }

    [Test]
    public async Task UnsupportedClosetKeepsPulseAndHasNoOverlay()
    {
        await CreateTestMap();

        EntityUid closet = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition("LockerBooze", SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));
            Assert.That(SComp<ClosetDoorAnimationComponent>(closet).Enabled, Is.False);
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        var sawPulse = false;
        for (var i = 0; i < 20; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                var clientCloset = ToClientUid(closet);
                if (CEntMan.System<AnimationPlayerSystem>().HasRunningAnimation(
                    clientCloset, "vanguard-container-pop"))
                {
                    sawPulse = true;
                }
            });
        }

        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(FindOverlay(out _), Is.False,
                    "a closet without a door back asset must not create a door overlay");
                Assert.That(sawPulse, Is.True,
                    "an unsupported closet must keep the old container pulse");
            });
        });
    }

    [Test]
    public async Task RapidOpenCloseUsesOneOverlayAndCleansUp()
    {
        await CreateTestMap();

        EntityUid closet = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition("ClosetTool", SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });
        await RunTicksSync(2);
        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().CloseStorage((closet, storage));
        });
        await RunTicksSync(2);
        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        await RunTicksSync(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(FindOverlay(out var first), Is.True);
            Assert.That(FindOverlay(out var second), Is.True);
            Assert.That(first, Is.EqualTo(second), "rapid open/close must not leave two overlays");
        });

        await RunTicksSync(30);
        await Client.WaitAssertion(() => Assert.That(FindOverlay(out _), Is.False));
    }


    [TestCase("ClosetTool")]
    [TestCase("ClosetEmergencyN2")]
    [TestCase("LockerMedical")]
    public async Task OpeningAngleAdvancesMonotonically(string prototype)
    {
        await CreateTestMap();

        EntityUid closet = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition(prototype, SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        var sawOverlay = false;
        var lastAngle = -1f;

        for (var i = 0; i < 40; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                if (!FindOverlay(out var overlay))
                    return;

                var sprite = CComp<SpriteComponent>(overlay);
                if (!CEntMan.System<SpriteSystem>().TryGetLayer((overlay, sprite), 0, out var layer, false))
                    return;

                sawOverlay = true;
                var matrix = layer!.LocalMatrix;
                var angle = MathF.Atan2(-matrix.M12 / 0.2f, matrix.M11) * 180f / MathF.PI;
                Assert.That(angle, Is.GreaterThanOrEqualTo(lastAngle - 0.5f),
                    $"opening angle must not jump backwards ({prototype})");
                lastAngle = angle;
            });
        }

        Assert.That(sawOverlay, Is.True, $"opening animation missing for {prototype}");
    }

    [Test]
    public async Task OpenSoundIsBroadcastThroughPredictedAudio()
    {
        await CreateTestMap();

        EntityUid closet = default;
        EntityUid opener = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates;
            closet = SSpawnAtPosition("ClosetTool", coords.Offset(new Vector2(1f, 0f)));
            opener = SSpawnAtPosition("IntegrationTestMarker", coords.Offset(new Vector2(-1f, 0f)));
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage), opener);
        });

        await Server.WaitAssertion(() =>
        {
            var found = false;
            var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
            {
                if (audio.ExcludedEntity != opener)
                    continue;

                found = true;
                break;
            }

            Assert.That(found, Is.True,
                "the open sound must go through the predicted-audio broadcast so other clients hear it");
        });

        await RunTicksSync(30);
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
