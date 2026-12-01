using Content.Shared._VanGuard.Animation.ItemMove;
using Robust.Shared.Player;

namespace Content.Server._VanGuard.Animation.ItemMove;

public sealed partial class ItemMoveAnimationSystem : SharedItemMoveAnimationSystem
{
    protected override void Send(ItemMoveAnimationEvent ev)
    {
        var from = GetCoordinates(ev.From);
        if (!from.IsValid(EntityManager))
            return;

        RaiseNetworkEvent(ev, Filter.Pvs(from));
    }
}
