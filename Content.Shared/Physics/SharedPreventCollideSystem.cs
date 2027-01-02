using Robust.Shared.Physics.Events;

namespace Content.Shared.Physics;

public sealed partial class SharedPreventCollideSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PreventCollideComponent, PreventCollideEvent>(OnPreventCollide);
        // VG-Tweak Start: clear stale references when the ignored entity is deleted.
        SubscribeLocalEvent<EntityTerminatingEvent>(OnEntityTerminating);
    }

    private void OnPreventCollide(EntityUid uid, PreventCollideComponent component, ref PreventCollideEvent args)
    {
        if (component.Uid == args.OtherEntity)
            args.Cancelled = true;
    }

    // VG-Tweak Start: entity deletion must not leave a dangling networked EntityUid in PreventCollideComponent.
    private void OnEntityTerminating(ref EntityTerminatingEvent args)
    {
        var query = EntityQueryEnumerator<PreventCollideComponent>();
        while (query.MoveNext(out _, out var component))
        {
            if (component.Uid == args.Entity.Owner)
                component.Uid = EntityUid.Invalid;
        }
    }
    // VG-Tweak End
}
