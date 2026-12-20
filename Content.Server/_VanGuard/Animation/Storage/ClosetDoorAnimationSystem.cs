using Content.Shared._VanGuard.Animation.Storage;
using Robust.Shared.Player;

namespace Content.Server._VanGuard.Animation.Storage;

public sealed partial class ClosetDoorAnimationSystem : SharedClosetDoorAnimationSystem
{
    protected override void Send(ClosetDoorSwingEvent ev)
    {
        if (!TryGetEntity(ev.Closet, out var closet) || closet == null || !Exists(closet.Value))
            return;

        RaiseNetworkEvent(ev, Filter.Pvs(closet.Value));
    }
}
