using Content.Shared._VanGuard.Lathe;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Lathe;

/// <summary>
/// Applies the striped skin from the spray painter style to a lathe. The layer itself lives on the
/// base lathe prototype, this only colours and shows it.
/// </summary>
public sealed partial class LatheStripeVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LatheStripePaintedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<LatheStripePaintedComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<LatheStripePaintedComponent> ent, ref ComponentStartup args)
    {
        UpdateStripe(ent);
    }

    private void OnState(Entity<LatheStripePaintedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateStripe(ent);
    }

    private void UpdateStripe(Entity<LatheStripePaintedComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) ||
            !_sprite.LayerMapTryGet((ent, sprite), "stripe", out var layer, false))
        {
            return;
        }

        if (ent.Comp.Style is { } styleId &&
            ProtoMan.TryIndex<EntityPrototype>(styleId, out var style) &&
            style.TryComp<LatheStripeSkinComponent>(out var skin, EntityManager.ComponentFactory))
        {
            _sprite.LayerSetVisible((ent, sprite), layer, true);
            _sprite.LayerSetColor((ent, sprite), layer, skin.Color);
            return;
        }

        _sprite.LayerSetVisible((ent, sprite), layer, false);
    }
}
