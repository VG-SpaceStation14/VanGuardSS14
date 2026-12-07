using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Effects;

/// <summary>
/// Spawns short-lived smoke puffs while an entity with <see cref="FlammableComponent"/> is on fire.
/// The puffs are client-side only; the fire state comes from the existing appearance data.
/// </summary>
public sealed partial class BurningSmokeSystem : EntitySystem
{
    private const string Track = "vanguard-burning-smoke";
    private const string PuffPrototype = "EffectBurningSmoke";

    private const float MinInterval = 0.45f;
    private const float MaxInterval = 0.18f;
    private const float MaxStacks = 10f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly Dictionary<EntityUid, BurningState> _burning = new();
    private readonly List<EntityUid> _cleanup = new();

    private sealed class BurningState
    {
        public TimeSpan NextPuff;
        public float Stacks;
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FlammableComponent, AppearanceChangeEvent>(OnAppearanceChanged);
        SubscribeLocalEvent<FlammableComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FlammableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<AppearanceComponent, ComponentShutdown>(OnAppearanceShutdown);
    }

    private void OnStartup(Entity<FlammableComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<FlammableComponent> ent, ref ComponentShutdown args)
    {
        _burning.Remove(ent);
    }

    private void OnAppearanceChanged(Entity<FlammableComponent> ent, ref AppearanceChangeEvent args)
    {
        Refresh(ent);
    }

    private void OnAppearanceShutdown(Entity<AppearanceComponent> ent, ref ComponentShutdown args)
    {
        _burning.Remove(ent);
    }

    private void Refresh(Entity<FlammableComponent> ent)
    {
        if (!TryComp<AppearanceComponent>(ent, out var appearance))
        {
            _burning.Remove(ent);
            return;
        }

        if (!_appearance.TryGetData<bool>(ent, FireVisuals.OnFire, out var onFire, appearance) || !onFire)
        {
            _burning.Remove(ent);
            return;
        }

        var stacks = _appearance.TryGetData<float>(ent, FireVisuals.FireStacks, out var value, appearance)
            ? value
            : 1f;

        if (_burning.TryGetValue(ent, out var state))
            state.Stacks = stacks;
        else
            _burning[ent] = new BurningState { Stacks = stacks, NextPuff = _timing.CurTime };
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        var now = _timing.CurTime;
        _cleanup.Clear();

        foreach (var (uid, state) in _burning)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<AppearanceComponent>(uid))
            {
                _cleanup.Add(uid);
                continue;
            }

            if (now < state.NextPuff)
                continue;

            var coordinates = _transform.GetMapCoordinates(uid);
            if (coordinates.MapId == MapId.Nullspace)
            {
                state.NextPuff = now + TimeSpan.FromSeconds(MinInterval);
                continue;
            }

            SpawnPuff(coordinates);
            state.NextPuff = now + TimeSpan.FromSeconds(GetInterval(state.Stacks));
        }

        foreach (var uid in _cleanup)
            _burning.Remove(uid);
    }

    private void SpawnPuff(MapCoordinates coordinates)
    {
        if (!ProtoMan.HasIndex<EntityPrototype>(PuffPrototype))
            return;

        var offset = new Vector2(_random.NextFloat(-0.2f, 0.2f), _random.NextFloat(0f, 0.25f));
        var puff = Spawn(PuffPrototype, new MapCoordinates(coordinates.Position + offset, coordinates.MapId));

        if (!TryComp<SpriteComponent>(puff, out var sprite))
            return;

        var lifetime = _random.NextFloat(1.9f, 2.6f);
        EnsureComp<TimedDespawnComponent>(puff).Lifetime = lifetime;

        var startScale = _random.NextFloat(0.08f, 0.12f);
        var endScale = startScale * _random.NextFloat(2.2f, 3.0f);
        var startColor = new Color(0.32f, 0.32f, 0.32f, _random.NextFloat(0.45f, 0.75f));
        var endColor = new Color(0.18f, 0.18f, 0.18f, 0f);
        var rise = new Vector2(_random.NextFloat(-0.25f, 0.25f), _random.NextFloat(0.35f, 0.8f));
        var startRotation = Angle.FromDegrees(_random.NextFloat(0f, 360f));
        var spin = Angle.FromDegrees(_random.NextFloat(-40f, 40f));

        _sprite.SetRotation((puff, sprite), startRotation);
        _sprite.SetScale((puff, sprite), new Vector2(startScale, startScale));
        _sprite.SetColor((puff, sprite), startColor);

        _animation.Play(
            puff,
            BuildAnimation(lifetime, startScale, endScale, startColor, endColor, rise, startRotation, spin),
            Track);
    }

    private static float GetInterval(float stacks)
    {
        var t = Math.Clamp(stacks / MaxStacks, 0f, 1f);
        return MathHelper.Lerp(MinInterval, MaxInterval, t);
    }

    private static Robust.Client.Animations.Animation BuildAnimation(
        float lifetime,
        float startScale,
        float endScale,
        Color startColor,
        Color endColor,
        Vector2 rise,
        Angle startRotation,
        Angle spin)
    {
        return new Robust.Client.Animations.Animation
        {
            Length = TimeSpan.FromSeconds(lifetime),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0f),
                        new AnimationTrackProperty.KeyFrame(rise, lifetime),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Scale),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(new Vector2(startScale, startScale), 0f),
                        new AnimationTrackProperty.KeyFrame(new Vector2(endScale, endScale), lifetime),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(startColor, 0f),
                        new AnimationTrackProperty.KeyFrame(endColor, lifetime),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Rotation),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(startRotation, 0f),
                        new AnimationTrackProperty.KeyFrame(startRotation + spin, lifetime),
                    },
                },
            },
        };
    }
}
