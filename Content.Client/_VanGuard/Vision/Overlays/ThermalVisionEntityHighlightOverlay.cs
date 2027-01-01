// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Vision.Overlays;

public sealed class ThermalVisionEntityHighlightOverlay : BaseEntityHighlightOverlay
{
    public ThermalVisionEntityHighlightOverlay(ShaderPrototype shader) : base(shader)
        => ZIndex = (int?) OverlayZIndexes.ThermalVisionEntityHighlight;
}
