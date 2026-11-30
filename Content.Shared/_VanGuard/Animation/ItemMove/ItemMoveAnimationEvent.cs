using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Animation.ItemMove;

/// <summary>
/// Sent when an item has been moved and the clients should play a movement transition.
/// </summary>
/// <remarks>
/// The server always knows the exact source and destination coordinates before the move, so they are
/// carried explicitly instead of being reconstructed from the replicated transform. This keeps the
/// transition correct for items that are moved into nested containers.
/// </remarks>
[Serializable, NetSerializable]
public sealed class ItemMoveAnimationEvent : EntityEventArgs
{
    public readonly NetEntity Item;
    public readonly ItemMoveAnimationKind Kind;
    public readonly NetCoordinates From;
    public readonly NetCoordinates To;
    public readonly Angle Angle;

    /// <summary>
    /// Offset from the destination point, in the destination entity's local space. Used to aim
    /// hand/container transitions at a torso or hand position instead of the character origin.
    /// </summary>
    public readonly Vector2 VisualOffset;

    /// <summary>
    /// Container, hand or machine that received the item, when the move ends in one.
    /// Used to tell repeated moves of the same item apart.
    /// </summary>
    public readonly NetEntity? Destination;

    /// <summary>
    /// Whether the item stays visible in the world at the destination.
    /// </summary>
    public bool VisibleDestination => Kind == ItemMoveAnimationKind.Drop;

    public ItemMoveAnimationEvent(
        NetEntity item,
        ItemMoveAnimationKind kind,
        NetCoordinates from,
        NetCoordinates to,
        Angle angle,
        NetEntity? destination = null,
        Vector2 visualOffset = default)
    {
        Item = item;
        Kind = kind;
        From = from;
        To = to;
        Angle = angle;
        Destination = destination;
        VisualOffset = visualOffset;
    }
}
