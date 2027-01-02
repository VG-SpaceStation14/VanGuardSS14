using System.Numerics;
using Content.Client._VanGuard.Particles;
using Content.Shared._VanGuard.Particles;
using Content.Shared._VanGuard.Tools;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Tools;

/// <summary>
/// Spawns the welding spark and smoke particle emitters, and slides them along the welding seam.
/// </summary>
public sealed partial class WeldingSparksAnimationSystem : EntitySystem
{
    private static readonly ProtoId<ParticleEffectPrototype> SmokeEffect = "VgWeldingSmoke";
    private static readonly ProtoId<ParticleEffectPrototype> ContactCrossEffect = "VgWeldingContactCross";
    private static readonly ProtoId<ParticleEffectPrototype> ContactDotEffect = "VgWeldingContactDot";
    private static readonly TimeSpan ContactInterval = TimeSpan.FromSeconds(0.08);

    [Dependency] private ParticleSystem _particles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    private sealed class ActiveWelding
    {
        public EntityUid Target;
        public ActiveEmitter? Sparks;
        public ActiveEmitter? Smoke;
        public MapCoordinates Position;
        public Vector2 From;
        public Vector2 To;
        public TimeSpan Start;
        public TimeSpan Lifetime;
        public TimeSpan NextContact;
        public bool ContactCross;
        public int Id;
    }

    private readonly List<ActiveWelding> _active = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SpawnedWeldingSparksEvent>(OnSparkStarted);
        SubscribeNetworkEvent<StoppedWeldingSparksEvent>(OnSparkStopped);
        UpdatesBefore.Add(typeof(ParticleSystem));
    }

    private void OnSparkStarted(SpawnedWeldingSparksEvent args)
    {
        if (!TryGetEntity(args.ToolTarget, out var target))
            return;

        // The seam-offset component is optional: walls, windows and cyborgs use the center point.
        var from = Vector2.Zero;
        var to = Vector2.Zero;
        if (TryComp<WeldingSparksAnimationComponent>(target, out var offsets))
        {
            from = offsets.StartingOffset;
            to = offsets.EndingOffset ?? -from;
        }

        var overrides = new ParticleRuntimeOverrides { Duration = args.Lifetime };
        var sparks = _particles.CreateParticle(args.Effect, target.Value, attach: false, overrides: overrides);
        var smoke = _particles.CreateParticle(SmokeEffect, target.Value, attach: false, overrides: overrides);

        if (sparks == null && smoke == null)
            return;

        var state = new ActiveWelding
        {
            Target = target.Value,
            Sparks = sparks,
            Smoke = smoke,
            From = from,
            To = to,
            Start = _timing.CurTime,
            Lifetime = args.Lifetime,
            NextContact = _timing.CurTime,
            Id = args.Id,
        };
        _active.Add(state);
        UpdatePosition(state, 0f);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var state = _active[i];
            var elapsed = now - state.Start;
            if (!Exists(state.Target) || elapsed >= state.Lifetime)
            {
                StopEmitters(state);
                _active.RemoveAt(i);
                continue;
            }

            UpdatePosition(state, (float) Math.Clamp(elapsed.TotalSeconds / state.Lifetime.TotalSeconds, 0f, 1f));
            if (now >= state.NextContact)
                SpawnContact(state, now);
        }
    }

    private void OnSparkStopped(StoppedWeldingSparksEvent args)
    {
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            if (_active[i].Id != args.Id)
                continue;

            StopEmitters(_active[i]);
            _active.RemoveAt(i);
        }
    }

    private void StopEmitters(ActiveWelding state)
    {
        _particles.RemoveParticle(state.Sparks);
        _particles.RemoveParticle(state.Smoke);
    }

    private void SpawnContact(ActiveWelding state, TimeSpan now)
    {
        var effect = state.ContactCross ? ContactCrossEffect : ContactDotEffect;
        state.ContactCross = !state.ContactCross;
        state.NextContact = now + ContactInterval;
        _particles.CreateParticle(effect, state.Position);
    }

    private void UpdatePosition(ActiveWelding state, float progress)
    {
        if (!Exists(state.Target))
            return;

        var local = Vector2.Lerp(state.From, state.To, progress);
        var map = _transform.GetMapCoordinates(state.Target);
        var worldOffset = _transform.GetWorldRotation(state.Target).RotateVec(local);
        var position = new MapCoordinates(map.Position + worldOffset, map.MapId);

        state.Position = position;
        if (state.Sparks != null)
            state.Sparks.MapCoords = position;
        if (state.Smoke != null)
            state.Smoke.MapCoords = position;
    }
}
