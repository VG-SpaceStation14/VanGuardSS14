using Content.Shared._VanGuard.Washing;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Shows the separate water entity while the shower is running. It draws above mobs while the
/// fixture itself draws below them.
/// </summary>
public sealed partial class ShowerWaterVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShowerComponent, ItemToggleComponent>();

        while (query.MoveNext(out var uid, out _, out var toggle))
        {
            if (FindWater(uid) is not { } water
                || !TryComp<SpriteComponent>(water, out var sprite))
                continue;

            _sprite.SetVisible((water, sprite), toggle.Activated);
        }
    }

    private EntityUid? FindWater(EntityUid shower)
    {
        var children = Transform(shower).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!HasComp<ShowerWaterComponent>(child))
                continue;

            children.Dispose();
            return child;
        }

        children.Dispose();
        return null;
    }
}
