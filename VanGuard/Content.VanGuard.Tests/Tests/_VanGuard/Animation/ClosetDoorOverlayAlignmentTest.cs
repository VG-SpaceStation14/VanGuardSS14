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
/// Regression test for the door overlay jumping on rotated grids. The static door is positioned with
/// <see cref="SpriteComponent.Offset"/> in screen space (NoRotation sprites), while the overlay used to be
/// positioned with <see cref="TransformComponent.LocalPosition"/> in the parent's rotated space.
/// </summary>
[TestFixture]
public sealed class ClosetDoorOverlayAlignmentTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(180f)]
    [TestCase(270f)]
    public async Task OpeningOverlayUsesStaticDoorPosition(float rotationDegrees)
    {
        var closet = await SpawnRotatedCloset("ClosetEmergency", rotationDegrees);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            Assert.That(FindOverlay(out var overlay), Is.True, "overlay should exist");

            AssertOverlayMatchesStaticDoor(clientCloset, overlay, rotationDegrees);
        });

        // Let the swing finish so the test does not hand a pair with a live client-side overlay back to the pool.
        await RunTicksSync(30);
    }

    [TestCase(180f)]
    public async Task ClosingOverlayUsesStaticDoorPosition(float rotationDegrees)
    {
        var closet = await SpawnRotatedCloset("ClosetEmergency", rotationDegrees);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().OpenStorage((closet, storage));
        });

        // Let the opening swing finish.
        await RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            var storage = SComp<EntityStorageComponent>(closet);
            SEntMan.System<EntityStorageSystem>().CloseStorage((closet, storage));
        });

        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var clientCloset = ToClientUid(closet);
            Assert.That(FindOverlay(out var overlay), Is.True, "overlay should exist");

            AssertOverlayMatchesStaticDoor(clientCloset, overlay, rotationDegrees);
        });

        // Let the closing swing finish before the pair is returned to the pool.
        await RunTicksSync(30);
    }

    private async Task<EntityUid> SpawnRotatedCloset(string prototype, float rotationDegrees)
    {
        await CreateTestMap();

        EntityUid closet = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            closet = SSpawnAtPosition(prototype, SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f)));

            // Full-size closets are NoLocalRotation, so in game the rotation comes from a rotated grid.
            // Rotating the entity itself gives the same world rotation for the sprite offset math.
            if (rotationDegrees != 0f)
            {
                var xform = SComp<TransformComponent>(closet);
                var transform = SEntMan.System<SharedTransformSystem>();
                transform.SetNoLocalRotation(closet, false, xform);
                transform.SetLocalRotation(closet, Angle.FromDegrees(rotationDegrees), xform);
            }
        });

        await RunTicksSync(5);
        return closet;
    }

    private void AssertOverlayMatchesStaticDoor(EntityUid clientCloset, EntityUid overlay, float rotationDegrees)
    {
        var sprite = CComp<SpriteComponent>(clientCloset);
        var xform = CComp<TransformComponent>(clientCloset);
        var overlaySprite = CComp<SpriteComponent>(overlay);
        var overlayXform = CComp<TransformComponent>(overlay);
        var transform = CEntMan.System<SharedTransformSystem>();
        var spriteSystem = CEntMan.System<SpriteSystem>();

        Assert.That(spriteSystem.TryGetLayer((clientCloset, sprite), (int) StorageVisualLayers.Door, out var staticLayer, false),
            Is.True, "static door layer should exist");
        Assert.That(spriteSystem.TryGetLayer((overlay, overlaySprite), 0, out var overlayLayer, false),
            Is.True, "overlay layer should exist");

        var (closetWorldPos, closetWorldRot) = transform.GetWorldPositionRotation(xform);
        var (overlayWorldPos, overlayWorldRot) = transform.GetWorldPositionRotation(overlayXform);

        Assert.Multiple(() =>
        {
            Assert.That(closetWorldRot.EqualsApprox(Angle.FromDegrees(rotationDegrees), 0.001),
                Is.True, "the test closet should be rotated");
            Assert.That(overlayXform.LocalPosition, Is.EqualTo(Vector2.Zero),
                "the overlay transform must stay on the closet origin");
            Assert.That(overlaySprite.Offset, Is.EqualTo(sprite.Offset + staticLayer!.Offset),
                "the overlay must use the static door's sprite/layer offset");
        });

        // Reproduce the sprite renderer: sprite offset (screen space for NoRotation) then entity transform.
        var staticBaseMatrix = sprite.LocalMatrix * Matrix3Helpers.CreateTransform(
            closetWorldPos,
            sprite.NoRotation ? Angle.Zero : closetWorldRot);
        var overlayBaseMatrix = overlaySprite.LocalMatrix * Matrix3Helpers.CreateTransform(
            overlayWorldPos,
            overlaySprite.NoRotation ? Angle.Zero : overlayWorldRot);

        var staticBase = Vector2.Transform(Vector2.Zero, staticBaseMatrix);
        var overlayBase = Vector2.Transform(Vector2.Zero, overlayBaseMatrix);

        Assert.Multiple(() =>
        {
            Assert.That(overlayBase.X, Is.EqualTo(staticBase.X).Within(0.003f), "overlay X base mismatch");
            Assert.That(overlayBase.Y, Is.EqualTo(staticBase.Y).Within(0.003f), "overlay Y base mismatch");
            Assert.That(overlayLayer!.LocalMatrix.M22, Is.EqualTo(1f).Within(0.001f),
                "the door must keep its full height");
        });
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
