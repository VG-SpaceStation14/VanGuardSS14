using Content.Shared._VanGuard.Arrivals;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Client._VanGuard.Arrivals;

public sealed partial class ArrivalsClientSystem : EntitySystem
{
    private NetEntity? _targetMob;
    private NetEntity? _targetAnnouncer;
    private NetEntity? _localMob;
    private bool _readySent;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
        SubscribeNetworkEvent<ArrivalsWelcomeTargetEvent>(OnWelcomeTarget);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        TrySendReady();
    }

    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent ev)
    {
        _localMob = GetNetEntity(ev.Entity);
        _readySent = false;
        TrySendReady();
    }

    private void OnWelcomeTarget(ArrivalsWelcomeTargetEvent ev)
    {
        _targetMob = ev.Mob;
        _targetAnnouncer = ev.Announcer;
        _readySent = false;
        TrySendReady();
    }

    private void TrySendReady()
    {
        if (_readySent ||
            _targetMob is not { } mob ||
            _targetAnnouncer is not { } announcer ||
            _localMob != mob ||
            !TryGetEntity(announcer, out _))
        {
            return;
        }

        _readySent = true;
        RaiseNetworkEvent(new ArrivalsClientReadyEvent(mob));
    }
}
