using System.Numerics;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Body.Components;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Droplets;

/// <summary>
/// Spawns the short-lived droplet effects that visually show wetness and bleeding.
/// </summary>
/// <remarks>
/// This mirrors the reference SS13/BYOND droplet particle: a handful of small drops that appear
/// around the mob, fall a short distance and fade out. Droplets are plain lit sprites (no
/// <c>unshaded</c> shader) so that they dim in the dark like everything else.
///
/// The effect is entirely client-side: droplets are local entities that never exist on the server,
/// which keeps the network free of visual noise. Rendering order matches the reference as well,
/// <c>drawdepth: Effects</c> sits above mobs.
///
/// Wetness and bleeding are separate states with separate sources; this system only reuses the
/// droplet spawning code for both.
/// </remarks>
public sealed partial class DropletsSystem : EntitySystem
{
    private const string DropletPrototype = "EffectDroplet";
    private const string AnimationTrack = "vanguard-droplets";

    /// <summary>
    /// Colour of the reference water droplets.
    /// </summary>
    private static readonly Color WaterColor = Color.FromHex("#549EFF");

    /// <summary>
    /// Colour of the blood reagent, so bleed droplets match the puddles.
    /// </summary>
    private static readonly Color BloodColor = Color.FromHex("#800000");

    /// <summary>
    /// Seconds between droplets for each wetness bucket, indexed by <see cref="WetnessLevel"/>.
    /// </summary>
    private static readonly float[] WetnessIntervals = [0f, 1.1f, 0.7f, 0.45f, 0.3f];

    private const float MinBleedForDroplets = 0.5f;
    private const float SlowBleedInterval = 1.4f;
    private const float FastBleedInterval = 0.45f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _nextBloodDroplet = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodstreamComponent, ComponentShutdown>(OnBloodstreamShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        if (!ProtoMan.HasIndex<EntityPrototype>(DropletPrototype))
            return;

        var now = _timing.CurTime;

        EmitWetnessDroplets(now);
        EmitBloodDroplets(now);
    }

    private void EmitWetnessDroplets(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WetnessComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var wetness, out var sprite, out var xform))
        {
            if (wetness.VisualLevel == WetnessLevel.Dry)
                continue;

            var interval = WetnessIntervals[(int) wetness.VisualLevel];
            if (interval <= 0f || now < wetness.NextDroplet)
                continue;

            if (!IsVisible(uid, sprite))
                continue;

            wetness.NextDroplet = now + TimeSpan.FromSeconds(interval);
            SpawnDroplet(_transform.GetMapCoordinates(uid, xform), WaterColor);
        }
    }

    private void EmitBloodDroplets(TimeSpan now)
    {
        var query = EntityQueryEnumerator<BloodstreamComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var blood, out var sprite, out var xform))
        {
            if (blood.BleedAmount < MinBleedForDroplets)
            {
                _nextBloodDroplet.Remove(uid);
                continue;
            }

            if (now < _nextBloodDroplet.GetValueOrDefault(uid, TimeSpan.Zero))
                continue;

            if (!IsVisible(uid, sprite))
                continue;

            var severity = Math.Clamp(blood.BleedAmount / blood.MaxBleedAmount, 0f, 1f);
            var interval = MathHelper.Lerp(SlowBleedInterval, FastBleedInterval, severity);

            _nextBloodDroplet[uid] = now + TimeSpan.FromSeconds(interval);
            SpawnDroplet(_transform.GetMapCoordinates(uid, xform), BloodColor);
        }
    }

    private bool IsVisible(EntityUid uid, SpriteComponent sprite)
    {
        return sprite.Visible && !_container.IsEntityInContainer(uid);
    }

    /// <summary>
    /// Spawns one droplet that falls and fades out around the given position.
    /// </summary>
    private void SpawnDroplet(MapCoordinates coordinates, Color color)
    {
        var lifetime = _random.NextFloat(0.75f, 1.05f);

        // Start somewhere around the body and fall past the feet, like the reference emitter.
        var start = new Vector2(_random.NextFloat(-0.3f, 0.3f), _random.NextFloat(-0.1f, 0.35f));
        var drift = _random.NextFloat(-0.06f, 0.06f);
        var fall = _random.NextFloat(0.55f, 0.8f);

        // Three offset keyframes approximate gravity with linear interpolation.
        var mid = start + new Vector2(drift * 0.5f, -fall * 0.25f);
        var end = start + new Vector2(drift, -fall);

        var droplet = Spawn(DropletPrototype, coordinates);
        if (!TryComp<SpriteComponent>(droplet, out var sprite))
            return;

        _sprite.LayerSetRsiState((droplet, sprite), 0, _random.Prob(0.5f) ? "drop" : "dot");

        var scale = _random.NextFloat(0.9f, 1.1f);
        _sprite.SetScale((droplet, sprite), new Vector2(scale, scale));

        EnsureComp<TimedDespawnComponent>(droplet).Lifetime = lifetime;

        var startColor = color.WithAlpha(0.85f);
        var endColor = color.WithAlpha(0f);

        var animation = new Robust.Client.Animations.Animation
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
                        new AnimationTrackProperty.KeyFrame(start, 0f),
                        new AnimationTrackProperty.KeyFrame(mid, lifetime * 0.5f),
                        new AnimationTrackProperty.KeyFrame(end, lifetime * 0.5f),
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
                        new AnimationTrackProperty.KeyFrame(startColor, lifetime * 0.45f),
                        new AnimationTrackProperty.KeyFrame(endColor, lifetime * 0.55f),
                    },
                },
            },
        };

        _animation.Play(droplet, animation, AnimationTrack);
    }

    private void OnBloodstreamShutdown(Entity<BloodstreamComponent> ent, ref ComponentShutdown args)
    {
        _nextBloodDroplet.Remove(ent.Owner);
    }
}
