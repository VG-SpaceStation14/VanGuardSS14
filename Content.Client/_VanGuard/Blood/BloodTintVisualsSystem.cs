using Content.Shared._VanGuard.Blood;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Blood;

/// <summary>
/// Tints blood splashes and impact animations with the colour of the blood they were made from.
/// </summary>
public sealed partial class BloodTintVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodTintComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BloodTintComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<BloodTintComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnState(Entity<BloodTintComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent);
    }

    private void Apply(Entity<BloodTintComponent> ent)
    {
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
    }
}
