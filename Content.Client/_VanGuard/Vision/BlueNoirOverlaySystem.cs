// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Client._VanGuard.Vision.Overlays;
using Content.Client.Overlays;
using Content.Shared._VanGuard.Vision;
using Content.Shared.Inventory.Events;
using Robust.Client.Graphics;

namespace Content.Client._VanGuard.Vision;

public sealed partial class BlueNoirOverlaySystem : EquipmentHudSystem<BlueNoirOverlayComponent>
{
    [Dependency] private IOverlayManager _overlayMan = default!;

    private BlueNoirOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new();
        RefreshOverlay();
    }

    protected override void UpdateInternal(RefreshEquipmentHudEvent<BlueNoirOverlayComponent> component)
    {
        base.UpdateInternal(component);
        _overlayMan.AddOverlay(_overlay);
    }

    protected override void DeactivateInternal()
    {
        base.DeactivateInternal();
        _overlayMan.RemoveOverlay(_overlay);
    }
}
