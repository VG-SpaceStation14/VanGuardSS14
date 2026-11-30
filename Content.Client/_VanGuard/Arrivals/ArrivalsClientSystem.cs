using Content.Shared._VanGuard.Arrivals;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.Client._VanGuard.Arrivals;

public sealed partial class ArrivalsClientSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
    }

    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent ev)
    {
        RaiseNetworkEvent(new ArrivalsClientReadyEvent(GetNetEntity(ev.Entity)));
    }
}
