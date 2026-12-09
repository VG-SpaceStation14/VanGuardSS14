using System.Numerics;
using Content.Shared._VanGuard.Washing;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Draws the shower slightly towards the room, so the shower head sits on the wall edge and the
/// water falls onto the floor tile instead of the wall face. The offset follows the fixture
/// rotation, which the server side uses for the water stream as well, so the stream and the fixture
/// always line up.
/// </summary>
public sealed partial class ShowerVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShowerComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var shower, out var sprite, out var xform))
        {
            var offset = GetVisualOffset(xform) * shower.FrontOffset;

            if ((sprite.Offset - offset).LengthSquared() < 0.000001f)
                continue;

            _sprite.SetOffset((uid, sprite), offset);
        }
    }

    /// <summary>
    /// Only the vertical part of the front direction is used for drawing: shifting a side-facing
    /// shower sideways moved the water layer off the fixture, so side views keep the old position.
    /// Rotation 0 draws the south-facing sprite in Robust.
    /// </summary>
    public static Vector2 GetVisualOffset(TransformComponent xform)
    {
        var cardinal = (int) Math.Round(xform.LocalRotation.Theta / (Math.PI / 2)) % 4;

        return cardinal switch
        {
            0 => new Vector2(0f, -1f),
            2 => new Vector2(0f, 1f),
            _ => Vector2.Zero,
        };
    }
}
