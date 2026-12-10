using Content.Shared._VanGuard.WallBlood;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.WallBlood;

/// <summary>
/// Tints wall blood with the colour of the blood it was made from.
/// </summary>
public sealed partial class WallBloodVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WallBloodComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WallBloodComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<WallBloodComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnState(Entity<WallBloodComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent);
    }

    private void Apply(Entity<WallBloodComponent> ent)
    {
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
    }
}
