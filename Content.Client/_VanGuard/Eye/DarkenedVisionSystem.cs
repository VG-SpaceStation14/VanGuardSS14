// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Client.Overlays;
using Content.Client._VanGuard.Vision.Overlays;
using Content.Shared._VanGuard.Eye;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Client._VanGuard.Eye;

public sealed partial class DarkenedVisionSystem : SharedDarkenedVisionSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlayMan = default!;

    private DarkenedVisionOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DarkenedVisionComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<DarkenedVisionComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<DarkenedVisionComponent, LocalPlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<DarkenedVisionComponent, LocalPlayerDetachedEvent>(OnDetached);

        _overlay = new();
        UpdateOverlayRegistration();
    }

    public override void Shutdown()
    {
        _overlayMan.RemoveOverlay(_overlay);
        base.Shutdown();
    }

    private void OnAttached(Entity<DarkenedVisionComponent> ent, ref LocalPlayerAttachedEvent args)
        => UpdateOverlayRegistration();

    private void OnDetached(Entity<DarkenedVisionComponent> ent, ref LocalPlayerDetachedEvent args)
        => UpdateOverlayRegistration(ent.Owner);

    private void OnStartup(Entity<DarkenedVisionComponent> ent, ref ComponentStartup args)
        => UpdateOverlayRegistration();

    private void OnShutdown(Entity<DarkenedVisionComponent> ent, ref ComponentShutdown args)
        => UpdateOverlayRegistration(ent.Owner);

    private void UpdateOverlayRegistration(EntityUid? excludedEntity = null)
    {
        var localHasVision = _player.LocalEntity is { } local
            && local != excludedEntity
            && HasComp<DarkenedVisionComponent>(local);

        if (localHasVision)
            _overlayMan.AddOverlay(_overlay);
        else
            _overlayMan.RemoveOverlay(_overlay);
    }
}
