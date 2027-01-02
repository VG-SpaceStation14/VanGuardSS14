using System.Numerics;
using Content.Shared._VanGuard.Combat;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;

namespace Content.Client._VanGuard.Combat;

/// <summary>
/// Gives physical bullets the same kind of travelling beam trail StarLight's
/// hitscan bullets use. The bullet itself stays a normal projectile sprite;
/// this system only renders a stretched, animated trace state behind it.
/// </summary>
public sealed partial class ProjectileTracerSystem : EntitySystem
{
    private const string TraceEffect = "HitscanEffect";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _xformSys = default!;

    private readonly Dictionary<EntityUid, TraceState> _traces = new();

    private sealed class TraceState
    {
        public EntityUid Effect;
        public MapCoordinates Origin;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ProjectileTracerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ProjectileTracerComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<ProjectileTracerComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Trace is not SpriteSpecifier.Rsi rsi)
            return;

        var origin = _xformSys.GetMapCoordinates(ent);
        var effect = Spawn(TraceEffect, Transform(ent).Coordinates);

        if (!TryComp<SpriteComponent>(effect, out var sprite))
        {
            Del(effect);
            return;
        }

        if (TryComp<TimedDespawnComponent>(effect, out var despawn))
            despawn.Lifetime = 10f;

        _sprite.LayerSetSprite((effect, sprite), EffectLayers.Unshaded, rsi);
        _sprite.LayerSetRsiState((effect, sprite), EffectLayers.Unshaded, rsi.RsiState);
        _sprite.SetColor((effect, sprite), ent.Comp.Color);
        _sprite.SetScale((effect, sprite), new Vector2(0.05f, 0.5f));
        _sprite.SetOffset((effect, sprite), Vector2.Zero);
        sprite[EffectLayers.Unshaded].Visible = true;

        _traces[ent.Owner] = new TraceState
        {
            Effect = effect,
            Origin = origin,
        };
    }

    private void OnShutdown(Entity<ProjectileTracerComponent> ent, ref ComponentShutdown args)
    {
        if (_traces.Remove(ent.Owner, out var state) && !Deleted(state.Effect))
            Del(state.Effect);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_traces.Count == 0)
            return;

        List<EntityUid>? dead = null;
        foreach (var (uid, state) in _traces)
        {
            if (!Exists(uid) || !TryComp<ProjectileTracerComponent>(uid, out _))
            {
                if (!Deleted(state.Effect))
                    Del(state.Effect);
                (dead ??= new List<EntityUid>()).Add(uid);
                continue;
            }

            var current = _xformSys.GetMapCoordinates(uid);
            if (current.MapId != state.Origin.MapId)
            {
                if (!Deleted(state.Effect))
                    Del(state.Effect);
                (dead ??= new List<EntityUid>()).Add(uid);
                continue;
            }

            var delta = current.Position - state.Origin.Position;
            var distance = delta.Length();
            if (distance < 0.15f || Deleted(state.Effect) || !TryComp<SpriteComponent>(state.Effect, out var sprite))
                continue;

            var midpoint = (current.Position + state.Origin.Position) * 0.5f;
            _xformSys.SetMapCoordinates(state.Effect, new MapCoordinates(midpoint, current.MapId));
            _xformSys.SetWorldRotationNoLerp(state.Effect, delta.ToAngle());
            _sprite.SetScale((state.Effect, sprite), new Vector2(distance, 0.5f));
        }

        if (dead != null)
        {
            foreach (var uid in dead)
                _traces.Remove(uid);
        }
    }
}
