using System.Numerics;
using Content.Client.Animations;
using Content.Shared._VanGuard.Animation.ItemMove;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._VanGuard.Animation.ItemMove;

/// <summary>
/// Plays the client-side visual transition for a moved item.
/// </summary>
/// <remarks>
/// Every transition uses a short-lived copy of the item. For moves into hands and containers the copy
/// fades out at its destination. For drops the item is hidden at the destination and the copy flies
/// from the source to the destination; when it arrives the copy is removed and the real item is shown.
/// This keeps the visible movement independent of the authoritative transform and of container
/// prediction, which is important for the initiating player.
/// </remarks>
public sealed partial class ItemMoveAnimationSystem : SharedItemMoveAnimationSystem
{
    private const float MinDuration = 0.2f;
    private const float MaxDuration = 0.4f;
    private const float DurationPerMeter = 0.03f;
    private const float SameTileDuration = 0.25f;
    private const float ArcPerMeter = 0.08f;
    private const float MaxArc = 0.3f;
    private const float SameTileArc = 0.2f;
    private const float SameTileDistance = 0.02f;

    private static readonly TimeSpan DedupeWindow = TimeSpan.FromSeconds(1);

    [Dependency] private EntityPickupAnimationSystem _pickupAnimations = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, Transition> _transitions = new();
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

        _cleanup.Clear();
        foreach (var (item, transition) in _transitions)
        {
            if (!Exists(item)
                || !Exists(transition.Clone)
                || _timing.RealTime >= transition.EndTime)
            {
                _cleanup.Add(item);
                continue;
            }

            if (!transition.VisibleDestination)
                continue;

            // A sprite state update must not reveal the real item while the copy is still flying.
            if (TryComp<SpriteComponent>(item, out var sprite))
                _sprite.SetVisible((item, sprite), false);
        }

        foreach (var item in _cleanup)
            FinishTransition(item);

        _cleanupAccumulator += frameTime;
        if (_cleanupAccumulator < 1f)
            return;

        _cleanupAccumulator = 0f;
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

        // A local prediction is a new action: it must always animate, even if the previous
        // transition for the same item is still inside the dedupe window. The dedupe window is
        // for suppressing the server's echo of this action, not for suppressing local actions.
        Handle(ev, checkDuplicate: false);
    }

    private void OnNetworkEvent(ItemMoveAnimationEvent ev)
    {
        Handle(ev, checkDuplicate: true);
    }

    private void Handle(ItemMoveAnimationEvent ev, bool checkDuplicate)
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

        if (checkDuplicate && IsDuplicate(item.Value, ev.Kind, ev.Destination))
            return;

        var toWorld = toMap.Position;
        if (ev.VisualOffset != Vector2.Zero
            && ev.Destination != null
            && TryGetEntity(ev.Destination.Value, out var destination)
            && destination != null)
        {
            toWorld += _transform.GetWorldRotation(destination.Value).RotateVec(ev.VisualOffset);
        }

        var distance = (fromMap.Position - toWorld).Length();
        var sameTile = distance < SameTileDistance;
        var visible = ev.VisibleDestination;
        var duration = sameTile
            ? SameTileDuration
            : Math.Clamp(MinDuration + distance * DurationPerMeter, MinDuration, MaxDuration);
        var arc = visible
            ? (sameTile ? SameTileArc : Math.Clamp(distance * ArcPerMeter, 0.05f, MaxArc))
            : 0f;

        EntityUid? destinationOwner = null;
        if (ev.Destination != null
            && ev.Destination.Value != NetEntity.Invalid
            && TryGetEntity(ev.Destination.Value, out var destinationEntity)
            && destinationEntity != null)
        {
            destinationOwner = destinationEntity.Value;
        }

        if (!PlayTransition(item.Value, from, toWorld, ev.Angle, sameTile, visible, duration, arc, destinationOwner))
            return;

        _recent[item.Value] = new DedupeState(ev.Kind, ev.Destination, _timing.RealTime);
    }

    private bool PlayTransition(
        EntityUid item,
        EntityCoordinates from,
        Vector2 toWorld,
        Angle angle,
        bool sameTile,
        bool visibleDestination,
        float duration,
        float arc,
        EntityUid? destinationOwner)
    {
        if (!Exists(from.EntityId))
            return false;

        if (!TryComp<SpriteComponent>(item, out var sprite))
            return false;

        // Replace an older transition for the same item. The running visual is for a stale move.
        CancelTransition(item, removeDedupe: false);

        var finalLocal = Vector2.Transform(toWorld, _transform.GetInvWorldMatrix(from.EntityId));
        var clone = _pickupAnimations.AnimateEntityPickup(
            item,
            from,
            finalLocal,
            angle,
            sameTile,
            fadeOut: !visibleDestination,
            duration: duration,
            arcHeight: arc,
            finalAngle: visibleDestination ? Transform(item).LocalRotation : null);

        if (clone == null)
            return false;

        var originalVisible = sprite.Visible;
        if (visibleDestination)
            _sprite.SetVisible((item, sprite), false);

        _transitions[item] = new Transition
        {
            Clone = clone.Value,
            VisibleDestination = visibleDestination,
            OriginalVisible = originalVisible,
            EndTime = _timing.RealTime + TimeSpan.FromSeconds(duration),
            DestinationOwner = destinationOwner,
        };

        return true;
    }

    private void FinishTransition(EntityUid item)
    {
        if (!_transitions.Remove(item, out var transition))
            return;

        if (Exists(transition.Clone))
            Del(transition.Clone);

        if (transition.VisibleDestination
            && TryComp<SpriteComponent>(item, out var sprite))
        {
            _sprite.SetVisible((item, sprite), transition.OriginalVisible);
        }
    }

    private void CancelTransition(EntityUid item, bool removeDedupe)
    {
        if (!_transitions.Remove(item, out var transition))
            return;

        if (Exists(transition.Clone))
            Del(transition.Clone);

        if (transition.VisibleDestination
            && TryComp<SpriteComponent>(item, out var sprite))
        {
            _sprite.SetVisible((item, sprite), transition.OriginalVisible);
        }

        if (removeDedupe)
            _recent.Remove(item);
    }

    private void OnAnimationCompleted(AnimationCompletedEvent args)
    {
        // Finish at the exact moment the copy's animation ends so the authoritative item cannot be
        // invisible for a frame between the animation player deleting the copy and Update noticing.
        foreach (var (item, transition) in _transitions)
        {
            if (transition.Clone != args.Uid)
                continue;

            FinishTransition(item);
            return;
        }
    }

    private void OnItemInserted(EntGotInsertedIntoContainerMessage args)
    {
        if (!_transitions.TryGetValue(args.Entity, out var transition))
            return;

        // A visible drop is hidden for the whole flight. While the local prediction is being
        // reconciled the client can apply a server state that predates the drop and inserts the item
        // back into its source hand. Canceling the copy here would reveal the authoritative item at
        // its destination before the server event starts another copy. Keep the copy; a duplicate
        // server event is suppressed by the dedupe window. Concealed moves still cancel on an
        // unexpected container, because their copy is expected to end in the container it aimed at.
        if (transition.VisibleDestination)
            return;

        if (transition.DestinationOwner == null || args.Container.Owner == transition.DestinationOwner)
            return;

        CancelTransition(args.Entity, removeDedupe: true);
    }

    private void OnItemRemoved(EntGotRemovedFromContainerMessage args)
    {
        if (!_transitions.TryGetValue(args.Entity, out var transition))
            return;

        // The removal from the source hand is part of the authoritative drop itself and must not
        // cancel the copy that is already flying. A new move replaces the transition in PlayTransition.
        if (transition.VisibleDestination)
            return;

        CancelTransition(args.Entity, removeDedupe: true);
    }

    private bool IsDuplicate(EntityUid item, ItemMoveAnimationKind kind, NetEntity? destination)
    {
        return _recent.TryGetValue(item, out var previous)
               && previous.Kind == kind
               && previous.Destination == destination
               && _timing.RealTime - previous.Time < DedupeWindow;
    }

    private sealed class Transition
    {
        public EntityUid Clone;
        public bool VisibleDestination;
        public bool OriginalVisible;
        public TimeSpan EndTime;
        public EntityUid? DestinationOwner;
    }

    private readonly record struct DedupeState(ItemMoveAnimationKind Kind, NetEntity? Destination, TimeSpan Time);
}
