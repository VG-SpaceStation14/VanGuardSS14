using System.Numerics;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Shows the shower's water layer while it is running and lines it up with the fixture.
/// </summary>
/// <remarks>
/// The water is a normal sprite layer of the shower rather than a separate entity, so it is visible
/// and adjustable in the sprite component and follows the fixture's offset. The water art sits at a
/// different spot in every direction, so each direction has its own offset on
/// <see cref="ShowerComponent"/>; those values are networked and can be tweaked live on the server
/// entity.
/// </remarks>
public sealed partial class ShowerWaterVisualsSystem : EntitySystem
{
    private const string WaterLayerKey = "shower_water";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;

    private EntityQuery<SpriteComponent> _sprites;

    public override void Initialize()
    {
        base.Initialize();

        _sprites = GetEntityQuery<SpriteComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShowerComponent, ItemToggleComponent>();

        while (query.MoveNext(out var uid, out var shower, out var toggle))
        {
            if (!_sprites.TryGetComponent(uid, out var sprite))
                continue;

            var target = (uid, sprite);

            if (!_sprite.LayerMapTryGet(target, WaterLayerKey, out var index, false))
                continue;

            _sprite.LayerSetVisible(target, index, toggle.Activated);
            _sprite.LayerSetOffset(target, index, GetWaterOffset(shower, _transforms.GetWorldRotation(uid)));
        }
    }

    /// <summary>
    /// Picks the offset that matches the direction the sprite is drawn in. Rotation zero draws the
    /// south-facing sprite in Robust, matching the same cardinal mapping used for the sprite art.
    /// </summary>
    public static Vector2 GetWaterOffset(ShowerComponent shower, Angle worldRotation)
    {
        var cardinal = (int) Math.Round(worldRotation.Theta / (Math.PI / 2)) % 4;

        return cardinal switch
        {
            1 => shower.WaterOffsetEast,
            2 => shower.WaterOffsetNorth,
            3 => shower.WaterOffsetWest,
            _ => shower.WaterOffsetSouth,
        };
    }
}
