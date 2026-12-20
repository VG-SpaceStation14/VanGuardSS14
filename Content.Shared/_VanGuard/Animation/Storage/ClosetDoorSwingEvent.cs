using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Animation.Storage;

/// <summary>
/// Sent when a full-size closet's door starts a swing, so every client in PVS plays the transition.
/// </summary>
/// <remarks>
/// The replicated <see cref="EntityStorageComponent.Open"/> state and the storage visuals describe the
/// door's current pose, but they do not carry the transition itself. This one-shot event mirrors the item
/// move animation pattern: the server broadcasts the start, the initiating client plays it from its
/// prediction, and clients treat the server echo as a duplicate.
/// </remarks>
[Serializable, NetSerializable]
public sealed class ClosetDoorSwingEvent : EntityEventArgs
{
    public readonly NetEntity Closet;
    public readonly bool Opening;

    public ClosetDoorSwingEvent(NetEntity closet, bool opening)
    {
        Closet = closet;
        Opening = opening;
    }
}
