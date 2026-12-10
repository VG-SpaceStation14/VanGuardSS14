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
/// and adjustable in the sprite component and follows the fixture's offset. The only extra
/// adjustment is sideways: the water art is drawn on the wall side of the pipe, so east and west
/// showers need the layer moved onto the room side.
/// </remarks>
public sealed partial class ShowerWaterVisualsSystem : EntitySystem
{
    private const string WaterLayerKey = "shower_water";

    [Dependency] private SpriteSystem _sprite = default!;

    private EntityQuery<SpriteComponent> _sprites;

    /// <summary>
    /// Offset the water layer has in the prototype, before the side-view shift is added. Stored so
    /// the layer keeps any offset set in YAML or the sprite component instead of being zeroed.
    /// </summary>
    private readonly Dictionary<EntityUid, Vector2> _baseOffsets = new();

    public override void Initialize()
    {
        base.Initialize();

        _sprites = GetEntityQuery<SpriteComponent>();

        SubscribeLocalEvent<ShowerComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<ShowerComponent> ent, ref ComponentShutdown args)
    {
        _baseOffsets.Remove(ent.Owner);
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

            if (!_baseOffsets.TryGetValue(uid, out var baseOffset))
            {
                baseOffset = sprite.LayerData[index].Offset;
                _baseOffsets[uid] = baseOffset;
            }

            _sprite.LayerSetVisible(target, index, toggle.Activated);
            _sprite.LayerSetOffset(target, index, baseOffset + GetWaterOffset(Transform(uid), shower));
        }
    }

    private static Vector2 GetWaterOffset(TransformComponent xform, ShowerComponent shower)
    {
        var cardinal = (int) Math.Round(xform.LocalRotation.Theta / (Math.PI / 2)) % 4;

        return cardinal switch
        {
            1 => new Vector2(shower.WaterSideOffset, 0f),
            3 => new Vector2(-shower.WaterSideOffset, 0f),
            _ => Vector2.Zero,
        };
    }
}
