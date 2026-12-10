using System.Numerics;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Shows the shower's water layer while it is running and positions both the fixture and the water
/// like the reference: the fixture is nudged towards the wall and the water overlay towards the
/// room, so the stream falls in front of the shower head.
/// </summary>
/// <remarks>
/// The water is a normal sprite layer of the shower rather than a separate entity, so it follows
/// the fixture automatically. Every direction has its own pair of offsets on
/// <see cref="ShowerComponent"/>; those values are networked and can be tuned live on the server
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

            var cardinal = GetCardinal(_transforms.GetWorldRotation(uid));

            _sprite.SetOffset((uid, (SpriteComponent?) sprite), GetFixtureOffset(shower, cardinal));
            _sprite.LayerSetOffset(target, index, GetWaterOffset(shower, cardinal));
            _sprite.LayerSetVisible(target, index, toggle.Activated);
        }
    }

    private static int GetCardinal(Angle worldRotation)
    {
        return (int) Math.Round(worldRotation.Theta / (Math.PI / 2)) % 4;
    }

    /// <summary>
    /// Rotation zero draws the south-facing sprite in Robust, matching the same cardinal mapping
    /// used for the sprite art.
    /// </summary>
    private static Vector2 GetFixtureOffset(ShowerComponent shower, int cardinal)
    {
        return cardinal switch
        {
            1 => shower.FixtureOffsetEast,
            2 => shower.FixtureOffsetNorth,
            3 => shower.FixtureOffsetWest,
            _ => shower.FixtureOffsetSouth,
        };
    }

    private static Vector2 GetWaterOffset(ShowerComponent shower, int cardinal)
    {
        return cardinal switch
        {
            1 => shower.WaterOffsetEast,
            2 => shower.WaterOffsetNorth,
            3 => shower.WaterOffsetWest,
            _ => shower.WaterOffsetSouth,
        };
    }
}
