using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Arrivals;

/// <summary>
/// Tells the client which mob and announcer the pending welcome belongs to.
/// The client responds with <see cref="ArrivalsClientReadyEvent"/> only after the announcer entity is available.
/// </summary>
[Serializable, NetSerializable]
public sealed class ArrivalsWelcomeTargetEvent : EntityEventArgs
{
    public NetEntity Mob;
    public NetEntity Announcer;

    public ArrivalsWelcomeTargetEvent(NetEntity mob, NetEntity announcer)
    {
        Mob = mob;
        Announcer = announcer;
    }
}
