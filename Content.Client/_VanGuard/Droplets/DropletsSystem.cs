using System.Numerics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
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
    /// Fallback used when the bloodstream has no reference reagent.
    /// </summary>
    private static readonly Color FallbackBloodColor = Color.FromHex("#800000");

    /// <summary>
    /// Seconds between droplets for each wetness bucket, indexed by <see cref="WetnessLevel"/>.
    /// </summary>
    private static readonly float[] WetnessIntervals = [0f, 1.1f, 0.7f, 0.45f, 0.3f];

    /// <summary>
    /// Bleeding below this is not enough to visibly drip.
    /// </summary>
    private const float MinBleedForDroplets = 0.75f;

    /// <summary>
    /// Interval between bleed bursts at the weakest visible bleed.
    /// </summary>
    private const float SlowBleedInterval = 3f;

    /// <summary>
    /// Interval between bleed bursts at maximum bleeding.
    /// </summary>
    private const float FastBleedInterval = 0.35f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _nextBloodDroplet = new();
    private readonly Dictionary<(EntityUid Body, string Part), TimeSpan> _nextPartBloodDroplet = new();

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
            SpawnDroplet(_transform.GetMapCoordinates(uid, xform), _sprite.GetLocalBounds((uid, sprite)), WaterColor);
        }
    }

    private void EmitBloodDroplets(TimeSpan now)
    {
        var query = EntityQueryEnumerator<BloodstreamComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var blood, out var sprite, out var xform))
        {
            if (!IsVisible(uid, sprite))
                continue;

            var coordinates = _transform.GetMapCoordinates(uid, xform);
            var bounds = _sprite.GetLocalBounds((uid, sprite));
            var color = GetBloodColor(blood);

            // Anatomy mobs bleed from the wounded part, not from the whole sprite.
            if (TryComp<MedicalAnatomyComponent>(uid, out _) && TryComp<BodyComponent>(uid, out var body)
                && body.Organs != null)
            {
                foreach (var organ in body.Organs.ContainedEntities)
                {
                    if (!TryComp<MedicalPartComponent>(organ, out var part)
                        || part.Severed
                        || part.BleedSuppressed
                        || part.BleedRate < 0.3f)
                        continue;

                    var key = (uid, part.Part.Id);
                    if (now < _nextPartBloodDroplet.GetValueOrDefault(key, TimeSpan.Zero))
                        continue;

                    var severity = Math.Clamp(part.BleedRate / Math.Max(blood.MaxBleedAmount, 0.01f), 0f, 1f);
                    var interval = MathHelper.Lerp(SlowBleedInterval, FastBleedInterval, severity);
                    var droplets = 1 + (int) MathF.Round(severity * 2f);
                    _nextPartBloodDroplet[key] = now + TimeSpan.FromSeconds(interval);

                    var origin = GetPartDropletOrigin(part.Part.Id, bounds);
                    for (var i = 0; i < droplets; i++)
                        SpawnDroplet(coordinates, bounds, color, origin);
                }

                continue;
            }

            if (blood.BleedAmount < MinBleedForDroplets)
            {
                _nextBloodDroplet.Remove(uid);
                continue;
            }

            if (now < _nextBloodDroplet.GetValueOrDefault(uid, TimeSpan.Zero))
                continue;

            var fallbackSeverity = Math.Clamp(blood.BleedAmount / blood.MaxBleedAmount, 0f, 1f);
            var fallbackInterval = MathHelper.Lerp(SlowBleedInterval, FastBleedInterval, fallbackSeverity);
            var fallbackDroplets = 1 + (int) MathF.Round(fallbackSeverity * 2f);

            _nextBloodDroplet[uid] = now + TimeSpan.FromSeconds(fallbackInterval);

            for (var i = 0; i < fallbackDroplets; i++)
                SpawnDroplet(coordinates, bounds, color);
        }
    }

    /// <summary>
    ///     Approximate position of a part inside the mob sprite bounds, in normalized coordinates.
    /// </summary>
    private static Vector2 GetPartDropletOrigin(string part, Box2 bounds)
    {
        var (x, y) = part switch
        {
            "Head" => (0.5f, 0.82f),
            "Torso" => (0.5f, 0.55f),
            "ArmLeft" => (0.72f, 0.55f),
            "ArmRight" => (0.28f, 0.55f),
            "HandLeft" => (0.78f, 0.43f),
            "HandRight" => (0.22f, 0.43f),
            "LegLeft" => (0.6f, 0.3f),
            "LegRight" => (0.4f, 0.3f),
            "FootLeft" => (0.6f, 0.12f),
            "FootRight" => (0.4f, 0.12f),
            "Tail" => (0.68f, 0.3f),
            "Wing" => (0.2f, 0.62f),
            _ => (0.5f, 0.5f),
        };

        return new Vector2(bounds.Left + bounds.Width * x, bounds.Bottom + bounds.Height * y);
    }

    /// <summary>
    /// Uses the reagent the bloodstream is filled with, so ammonia-blooded species drip blue instead
    /// of red.
    /// </summary>
    private Color GetBloodColor(BloodstreamComponent blood)
    {
        var contents = blood.BloodReferenceSolution.Contents;
        if (contents.Count == 0)
            return FallbackBloodColor;

        if (!ProtoMan.TryIndex<ReagentPrototype>(contents[0].Reagent.Prototype, out var reagent))
            return FallbackBloodColor;

        return reagent.SubstanceColor;
    }

    private bool IsVisible(EntityUid uid, SpriteComponent sprite)
    {
        return sprite.Visible && !_container.IsEntityInContainer(uid);
    }

    /// <summary>
    /// Spawns one droplet that falls and fades out. Droplets are placed inside the sprite's own
    /// bounds, so they always appear next to the drawn pixels instead of floating in empty space.
    /// </summary>
    private void SpawnDroplet(MapCoordinates coordinates, Box2 bounds, Color color, Vector2? origin = null)
    {
        if (bounds.Width <= 0f || bounds.Height <= 0f)
            return;

        var lifetime = _random.NextFloat(0.75f, 1.05f);

        // Keep droplets away from the very edge of the sprite box: the corners of the bounding box
        // are usually empty for humanoid silhouettes.
        var inset = bounds.Size * 0.22f;
        var min = bounds.BottomLeft + inset;
        var max = bounds.TopRight - inset;

        var spawn = origin ?? new Vector2(
            _random.NextFloat(min.X, max.X),
            _random.NextFloat(min.Y, max.Y));

        if (origin != null)
        {
            spawn += new Vector2(
                _random.NextFloat(-0.06f, 0.06f) * bounds.Width,
                _random.NextFloat(-0.04f, 0.04f) * bounds.Height);
        }

        var drift = _random.NextFloat(-0.06f, 0.06f);
        var fall = _random.NextFloat(0.45f, 0.75f);

        // Three offset keyframes approximate gravity with linear interpolation.
        var start = Vector2.Zero;
        var mid = new Vector2(drift * 0.5f, -fall * 0.25f);
        var end = new Vector2(drift, -fall);

        var dropletPosition = new MapCoordinates(coordinates.Position + spawn, coordinates.MapId);
        var droplet = Spawn(DropletPrototype, dropletPosition);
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
