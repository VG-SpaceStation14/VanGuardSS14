using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Arrivals;

/// <summary>
/// Sent by the client once its local player has been attached to the mob.
/// The server uses this to deliver the first welcome after the client can resolve the announcer.
/// </summary>
[Serializable, NetSerializable]
public sealed class ArrivalsClientReadyEvent : EntityEventArgs
{
    public NetEntity Mob;

    public ArrivalsClientReadyEvent(NetEntity mob)
    {
        Mob = mob;
    }
}
