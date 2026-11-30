using System.Numerics;
using Content.Client.Animations;
using Content.Shared._VanGuard.Animation.ItemMove;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Animations;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Robust.Client.Animations.AnimationTrackProperty;
using AnimationClip = Robust.Client.Animations.Animation;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._VanGuard.Animation.ItemMove;

/// <summary>
/// Plays the client-side visual transition for a moved item.
/// </summary>
/// <remarks>
/// Items that stay visible in the world (drops) animate their real sprite from the source towards the
/// destination. Items that end up inside a hand or container (pickups, stores) use a short-lived
/// sprite copy, because the real entity is not drawn while it is contained.
/// </remarks>
public sealed partial class ItemMoveAnimationSystem : SharedItemMoveAnimationSystem
{
    private const string SettleKey = "vg-item-drop-settle";
    private const float SettleDuration = 0.25f;
    private const float MaxSettleDistance = 1.5f;
    private const float SettleStartScale = 0.7f;
    private const float SettleMaxRotation = 30f;
    private const float SameTileDistance = 0.1f;

    private static readonly TimeSpan DedupeWindow = TimeSpan.FromMilliseconds(500);

    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private EntityPickupAnimationSystem _pickupAnimations = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, SettleState> _settles = new();
    private readonly Dictionary<EntityUid, EntityUid> _pickupClones = new();
    private readonly Dictionary<EntityUid, DedupeState> _recent = new();
    private readonly List<EntityUid> _cleanup = new();

    private float _cleanupAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ItemMoveAnimationEvent>(OnNetworkEvent);
        SubscribeLocalEvent<AnimationCompletedEvent>(OnAnimationCompleted);
        SubscribeLocalEvent<EntGotInsertedIntoContainerMessage>(OnItemInserted);
        SubscribeLocalEvent<EntGotRemovedFromContainerMessage>(OnItemRemoved);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Sprite state updates can restore the original depth while a settle is running. Keep the
        // temporary depth applied for the duration of the transition.
        foreach (var item in _settles.Keys)
        {
            if (TryComp<SpriteComponent>(item, out var sprite))
                _sprite.SetDrawDepth((item, sprite), Math.Max(sprite.DrawDepth, (int) ContentDrawDepth.OverMobs));
        }

        _cleanupAccumulator += frameTime;
        if (_cleanupAccumulator < 1f)
            return;

        _cleanupAccumulator = 0f;

        _cleanup.Clear();
        foreach (var item in _settles.Keys)
        {
            if (!Exists(item))
                _cleanup.Add(item);
        }

        foreach (var item in _cleanup)
            _settles.Remove(item);

        _cleanup.Clear();
        foreach (var (item, clone) in _pickupClones)
        {
            if (!Exists(clone))
                _cleanup.Add(item);
        }

        foreach (var item in _cleanup)
            _pickupClones.Remove(item);

        _cleanup.Clear();
        var cutoff = _timing.RealTime - DedupeWindow - DedupeWindow;
        foreach (var (item, state) in _recent)
        {
            if (state.Time < cutoff)
                _cleanup.Add(item);
        }

        foreach (var item in _cleanup)
            _recent.Remove(item);
    }

    protected override void Send(ItemMoveAnimationEvent ev)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        Handle(ev);
    }

    private void OnNetworkEvent(ItemMoveAnimationEvent ev)
    {
        Handle(ev);
    }

    private void Handle(ItemMoveAnimationEvent ev)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (!TryGetEntity(ev.Item, out var item) || item == null)
            return;

        if (!Exists(item.Value) || TerminatingOrDeleted(item.Value) || IsPaused(item.Value))
            return;

        var from = GetCoordinates(ev.From);
        var to = GetCoordinates(ev.To);
        if (!from.IsValid(EntityManager) || !to.IsValid(EntityManager))
            return;

        var fromMap = _transform.ToMapCoordinates(from);
        var toMap = _transform.ToMapCoordinates(to);
        if (fromMap.MapId != toMap.MapId)
            return;

        if (ShouldSkipDuplicate(item.Value, ev.Kind, ev.Destination))
            return;

        var distanceSquared = (fromMap.Position - toMap.Position).LengthSquared();
        var sameTile = distanceSquared < SameTileDistance * SameTileDistance;

        if (ev.VisibleDestination)
            PlayDropSettle(item.Value, fromMap.Position, toMap.Position, sameTile);
        else
            PlayPickup(item.Value, from, toMap.Position, ev.Angle, sameTile);
    }

    private void PlayPickup(
        EntityUid item,
        EntityCoordinates from,
        Vector2 toWorld,
        Angle angle,
        bool sameTile)
    {
        if (!Exists(from.EntityId))
            return;

        // A pending drop settle would fight the pickup copy for the same sprite.
        if (_settles.ContainsKey(item))
            RestoreSettle(item);

        // Drop a still-running copy from an earlier move: the item has moved again.
        if (_pickupClones.Remove(item, out var previous) && Exists(previous))
            Del(previous);

        var finalLocal = Vector2.Transform(toWorld, _transform.GetInvWorldMatrix(from.EntityId));
        var clone = _pickupAnimations.AnimateEntityPickup(item, from, finalLocal, angle, sameTile);

        if (clone != null)
            _pickupClones[item] = clone.Value;
    }

    private void PlayDropSettle(EntityUid item, Vector2 fromWorld, Vector2 toWorld, bool sameTile)
    {
        if (!TryComp<SpriteComponent>(item, out var sprite))
            return;

        if (_settles.ContainsKey(item))
            RestoreSettle(item);

        // The item is visible at its destination now; a flying copy would duplicate it.
        if (_pickupClones.Remove(item, out var clone) && Exists(clone))
            Del(clone);

        var finalOffset = sprite.Offset;
        var finalRotation = sprite.Rotation;
        var finalScale = sprite.Scale;
        var finalColor = sprite.Color;
        var finalDrawDepth = sprite.DrawDepth;

        var delta = fromWorld - toWorld;
        if (delta.LengthSquared() > MaxSettleDistance * MaxSettleDistance)
            delta = Vector2.Normalize(delta) * MaxSettleDistance;

        if (delta.LengthSquared() > 0f)
            delta = (-_transform.GetWorldRotation(item)).RotateVec(delta);

        if (sameTile)
        {
            delta += new Vector2(
                _random.NextFloat(-6f, 6f) / EyeManager.PixelsPerMeter,
                10f / EyeManager.PixelsPerMeter);
        }

        var startOffset = finalOffset + delta;
        var startRotation = finalRotation + Angle.FromDegrees(_random.NextFloat(-SettleMaxRotation, SettleMaxRotation));
        var startScale = finalScale * SettleStartScale;
        var startColor = finalColor.WithAlpha(0f);

        var animation = new AnimationClip
        {
            Length = TimeSpan.FromSeconds(SettleDuration),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(startOffset, 0f),
                        new KeyFrame(finalOffset, SettleDuration, Easings.OutCubic),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Rotation),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(startRotation, 0f),
                        new KeyFrame(finalRotation, SettleDuration, Easings.OutCubic),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Scale),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(startScale, 0f),
                        new KeyFrame(finalScale, SettleDuration, Easings.OutCubic),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(startColor, 0f),
                        new KeyFrame(finalColor, SettleDuration, Easings.OutCubic),
                    },
                },
            },
        };

        _settles[item] = new SettleState(finalOffset, finalRotation, finalScale, finalColor, finalDrawDepth);

        // Apply the displaced state before the first animation frame, otherwise the item would be
        // rendered at its destination for one frame and then snap back to the source.
        _sprite.SetOffset((item, sprite), startOffset);
        _sprite.SetRotation((item, sprite), startRotation);
        _sprite.SetScale((item, sprite), startScale);
        _sprite.SetColor((item, sprite), startColor);

        // The item travels from the hand across the holder, so it must temporarily draw above mobs.
        // The original depth is restored when the settle finishes or is cancelled.
        _sprite.SetDrawDepth((item, sprite), Math.Max(finalDrawDepth, (int) ContentDrawDepth.OverMobs));

        _animations.Play(item, animation, SettleKey);
    }

    private void RestoreSettle(EntityUid item)
    {
        if (!_settles.Remove(item, out var state))
            return;

        // Remove the state first: stopping the animation raises AnimationCompletedEvent synchronously.
        _animations.Stop(item, SettleKey);

        if (!TryComp<SpriteComponent>(item, out var sprite))
            return;

        _sprite.SetOffset((item, sprite), state.Offset);
        _sprite.SetRotation((item, sprite), state.Rotation);
        _sprite.SetScale((item, sprite), state.Scale);
        _sprite.SetColor((item, sprite), state.Color);
        _sprite.SetDrawDepth((item, sprite), state.DrawDepth);
    }

    private void OnAnimationCompleted(AnimationCompletedEvent args)
    {
        if (args.Key != SettleKey)
            return;

        if (!args.Finished)
        {
            RestoreSettle(args.Uid);
            return;
        }

        if (_settles.Remove(args.Uid, out var state) && TryComp<SpriteComponent>(args.Uid, out var sprite))
            _sprite.SetDrawDepth((args.Uid, sprite), state.DrawDepth);
    }

    private void OnItemInserted(EntGotInsertedIntoContainerMessage args)
    {
        if (_settles.ContainsKey(args.Entity))
            RestoreSettle(args.Entity);
    }

    private void OnItemRemoved(EntGotRemovedFromContainerMessage args)
    {
        if (_settles.ContainsKey(args.Entity))
            RestoreSettle(args.Entity);
    }

    private bool ShouldSkipDuplicate(EntityUid item, ItemMoveAnimationKind kind, NetEntity? destination)
    {
        var now = _timing.RealTime;

        if (_recent.TryGetValue(item, out var previous)
            && previous.Kind == kind
            && previous.Destination == destination
            && now - previous.Time < DedupeWindow)
        {
            return true;
        }

        _recent[item] = new DedupeState(kind, destination, now);
        return false;
    }

    private readonly record struct SettleState(Vector2 Offset, Angle Rotation, Vector2 Scale, Color Color, int DrawDepth);

    private readonly record struct DedupeState(ItemMoveAnimationKind Kind, NetEntity? Destination, TimeSpan Time);
}
