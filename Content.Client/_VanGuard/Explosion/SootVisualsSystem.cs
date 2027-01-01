// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Client.Graphics;

namespace Content.Client._VanGuard.Explosion;

public sealed partial class SootVisualsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new FloorSootOverlay());
        _overlays.AddOverlay(new WallSootOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<FloorSootOverlay>();
        _overlays.RemoveOverlay<WallSootOverlay>();
    }
}
