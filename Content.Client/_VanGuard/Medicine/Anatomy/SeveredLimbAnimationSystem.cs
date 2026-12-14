using System.Numerics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Animates a severed limb flying out of the body. The limb itself is already at its landing
///     position on the server; the sprite starts offset towards the body and spins into place.
/// </summary>
public sealed partial class SeveredLimbAnimationSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SeveredLimbAnimationComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<SeveredLimbAnimationComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
        {
            _sprite.SetOffset((ent, sprite), Vector2.Zero);
            _sprite.SetRotation((ent, sprite), Angle.Zero);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SeveredLimbAnimationComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var anim, out var sprite))
        {
            var elapsed = (_timing.CurTime - anim.StartedAt).TotalSeconds;
            var progress = Math.Clamp((float) elapsed / MathF.Max(0.01f, anim.Duration), 0f, 1f);

            _sprite.SetOffset((uid, sprite), anim.StartOffset * (1f - progress));
            _sprite.SetRotation((uid, sprite), Angle.FromDegrees(120f * progress));

            if (progress < 1f)
                continue;

            _sprite.SetOffset((uid, sprite), Vector2.Zero);
            _sprite.SetRotation((uid, sprite), Angle.Zero);
            RemCompDeferred<SeveredLimbAnimationComponent>(uid);
        }
    }
}
