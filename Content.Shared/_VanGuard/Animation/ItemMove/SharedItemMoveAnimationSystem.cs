using System.Numerics;
using Content.Shared.Item;
using Robust.Shared.Map;

namespace Content.Shared._VanGuard.Animation.ItemMove;

/// <summary>
/// Requests client-side visual transitions for item movement.
/// </summary>
/// <remarks>
/// The authoritative move is never delayed: callers capture the source and destination coordinates
/// and invoke <see cref="Play"/> after the move succeeds. The client plays a transition that is
/// anchored at the source, so the item appears to travel as part of the interaction.
/// </remarks>
public abstract partial class SharedItemMoveAnimationSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public void Play(
        EntityUid item,
        ItemMoveAnimationKind kind,
        EntityCoordinates from,
        EntityCoordinates to,
        Angle angle,
        EntityUid? destination = null,
        Vector2 visualOffset = default)
    {
        if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item))
            return;

        if (!HasComp<ItemComponent>(item))
            return;

        if (!from.IsValid(EntityManager) || !to.IsValid(EntityManager))
            return;

        if (kind == ItemMoveAnimationKind.Store)
        {
            // A held item's coordinates are local to its holder. Sending them as the source would
            // parent the client copy to the moving character, so its destination would travel with
            // the character instead of staying at the container. Use the same mover frame that the
            // drop path captures, which anchors both endpoints to the grid or map.
            from = _transform.GetMoverCoordinates(from);
            to = _transform.GetMoverCoordinates(to);
        }

        var fromMap = _transform.ToMapCoordinates(from);
        var toMap = _transform.ToMapCoordinates(to);
        if (fromMap.MapId != toMap.MapId)
            return;

        Send(new ItemMoveAnimationEvent(
            GetNetEntity(item),
            kind,
            GetNetCoordinates(from),
            GetNetCoordinates(to),
            angle,
            destination == null ? NetEntity.Invalid : GetNetEntity(destination.Value),
            visualOffset));
    }

    /// <summary>
    /// Delivers the event to the local client or broadcasts it from the server.
    /// </summary>
    protected abstract void Send(ItemMoveAnimationEvent ev);
}
