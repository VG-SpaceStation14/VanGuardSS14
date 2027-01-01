// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.Vision;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Vision.Overlays;

public sealed class ThermalVisionOverlay : BaseVisionOverlay
{
    private readonly ShaderInstance _alternativeShader;

    public ThermalVisionOverlay(ShaderPrototype shader, ShaderPrototype alternativeShader) : base(shader)
    {
        _alternativeShader = alternativeShader.InstanceUnique();
        ZIndex = (int?) OverlayZIndexes.ThermalVision;
    }

    protected override ShaderInstance GetShader(EntityUid viewer)
        => EntityManager.TryGetComponent<ThermalVisionComponent>(viewer, out var component)
           && component.UseAlternativeShader
            ? _alternativeShader
            : base.GetShader(viewer);
}
