using Content.Shared._VanGuard.Character.SeeOver;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Client._VanGuard.Character.SeeOver;

/// <summary>
/// Lowers the draw depth of <see cref="SeeOverVisualsComponent"/> obstacles for the local player
/// when their mob belongs to the matching group.
/// </summary>
public sealed partial class SeeOverSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SeeOverVisualsComponent, ComponentStartup>(OnVisualsStartup);
        SubscribeLocalEvent<SeeOverVisualsComponent, ComponentShutdown>(OnVisualsShutdown);
        SubscribeLocalEvent<SeeOverVisualsComponent, AppearanceChangeEvent>(OnVisualsAppearance);

        SubscribeLocalEvent<SeeOverComponent, ComponentStartup>(OnViewerStartup);
        SubscribeLocalEvent<SeeOverComponent, ComponentShutdown>(OnViewerShutdown);
        SubscribeLocalEvent<SeeOverComponent, AfterAutoHandleStateEvent>(OnViewerState);

        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnPlayerDetached);
    }

    private void OnVisualsStartup(Entity<SeeOverVisualsComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnVisualsShutdown(Entity<SeeOverVisualsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprite.SetDrawDepth((ent.Owner, sprite), ent.Comp.NormalDrawDepth);
    }

    private void OnVisualsAppearance(Entity<SeeOverVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        Apply(ent);
    }

    private void OnViewerStartup(Entity<SeeOverComponent> ent, ref ComponentStartup args)
    {
        if (_player.LocalEntity == ent.Owner)
            RefreshAll();
    }

    private void OnViewerShutdown(Entity<SeeOverComponent> ent, ref ComponentShutdown args)
    {
        if (_player.LocalEntity == ent.Owner)
            RefreshAll();
    }

    private void OnViewerState(Entity<SeeOverComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_player.LocalEntity == ent.Owner)
            RefreshAll();
    }

    private void OnPlayerAttached(LocalPlayerAttachedEvent args)
    {
        RefreshAll();
    }

    private void OnPlayerDetached(LocalPlayerDetachedEvent args)
    {
        RefreshAll();
    }

    private void RefreshAll()
    {
        var groups = GetLocalGroups();
        var query = EntityQueryEnumerator<SeeOverVisualsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var visuals, out var sprite))
        {
            Apply((uid, visuals, sprite), groups);
        }
    }

    private void Apply(Entity<SeeOverVisualsComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        Apply((ent.Owner, ent.Comp, sprite), GetLocalGroups());
    }

    private void Apply(
        Entity<SeeOverVisualsComponent, SpriteComponent> ent,
        HashSet<string> groups)
    {
        var depth = groups.Contains(ent.Comp1.Group)
            ? ent.Comp1.LoweredDrawDepth
            : ent.Comp1.NormalDrawDepth;

        _sprite.SetDrawDepth((ent.Owner, ent.Comp2), depth);
    }

    private HashSet<string> GetLocalGroups()
    {
        if (_player.LocalEntity is not { } local
            || !TryComp<SeeOverComponent>(local, out var seeOver))
        {
            return new HashSet<string>();
        }

        return new HashSet<string>(seeOver.Groups);
    }
}
