using Content.Shared._VanGuard.Combat;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Combat;

public sealed partial class ProjectileTracerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ProjectileTracerComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<ProjectileTracerComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Trace is not { } trace || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var layer = _sprite.AddLayer((ent, sprite), trace, 0);
        if (layer < 0)
            return;

        _sprite.LayerSetColor((ent, sprite), layer, ent.Comp.Color);
        sprite.LayerSetShader(layer, "unshaded");
    }
}
