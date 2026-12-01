namespace Content.Shared._VanGuard.Animation.ItemMove;

/// <summary>
/// Describes why an item is being moved, which selects the client-side visual transition.
/// </summary>
public enum ItemMoveAnimationKind : byte
{
    /// <summary>
    /// The item is moved into a hand or a container and is no longer visible at its old location.
    /// </summary>
    Pickup,

    /// <summary>
    /// The item is moved into the world and remains visible at the destination.
    /// </summary>
    Drop,

    /// <summary>
    /// The item is moved from one container to another.
    /// </summary>
    Store,
}
