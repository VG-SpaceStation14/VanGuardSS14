using System.Numerics;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Shows the shower's water layer while it is running and lines it up with the fixture.
/// </summary>
/// <remarks>
/// The water is a normal sprite layer of the shower rather than a separate entity, so it is visible
/// and adjustable in the sprite component, follows the fixture's offset and is drawn for every
/// direction by the same art, so no per-direction adjustment is needed.
/// </remarks>
public sealed partial class ShowerWaterVisualsSystem : EntitySystem
{
    private const string WaterLayerKey = "shower_water";

    [Dependency] private SpriteSystem _sprite = default!;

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
            _sprite.LayerSetOffset(target, index, GetWaterOffset(Transform(uid)));
        }
    }

    /// <summary>
    /// The water art sits at a different spot in every direction, so the layer is nudged per
    /// rotation. These values were tuned in game against the fixture offset.
    /// </summary>
    private static Vector2 GetWaterOffset(TransformComponent xform)
    {
        var cardinal = (int) Math.Round(xform.LocalRotation.Theta / (Math.PI / 2)) % 4;

        return cardinal switch
        {
            1 => new Vector2(0f, -0.5f),
            2 => new Vector2(0f, -0.7f),
            3 => new Vector2(0f, -0.5f),
            _ => Vector2.Zero,
        };
    }
}
