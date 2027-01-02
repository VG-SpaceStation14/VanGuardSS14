// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Client._VanGuard.Light;
using Content.Client._VanGuard.Overlays;
using Content.Shared._VanGuard.CCVars;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._VanGuard.VisualEffects;

/// <summary>
///     Owns the screen post pipeline: ScreenPostProcess, global illumination
///     and the light-map tonemap overlay.
/// </summary>
public sealed partial class ScreenPostProcessSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();

        _overlays.AddOverlay(new ScreenPostProcessOverlay());
        _overlays.AddOverlay(new CP14BasePostProcessOverlay());

        Subs.CVar(_cfg, StarlightCCVars.LightTonemap, _ => UpdateTonemapOverlay());
        Subs.CVar(_cfg, StarlightCCVars.LightBoost, _ => UpdateTonemapOverlay());
        Subs.CVar(_cfg, StarlightCCVars.GlobalIllumination, _ => UpdateGlobalIlluminationOverlay());
        UpdateTonemapOverlay();
        UpdateGlobalIlluminationOverlay();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlays.RemoveOverlay<GlobalIlluminationOverlay>();
        _overlays.RemoveOverlay<LightTonemapOverlay>();
        _overlays.RemoveOverlay<CP14BasePostProcessOverlay>();
        _overlays.RemoveOverlay<ScreenPostProcessOverlay>();
    }

    private void UpdateGlobalIlluminationOverlay()
    {
        if (_cfg.GetCVar(StarlightCCVars.GlobalIllumination))
        {
            if (!_overlays.HasOverlay<GlobalIlluminationOverlay>())
                _overlays.AddOverlay(new GlobalIlluminationOverlay());
        }
        else if (_overlays.HasOverlay<GlobalIlluminationOverlay>())
        {
            _overlays.RemoveOverlay<GlobalIlluminationOverlay>();
        }
    }

    private void UpdateTonemapOverlay()
    {
        var enabled = _cfg.GetCVar(StarlightCCVars.LightTonemap)
            || _cfg.GetCVar(StarlightCCVars.LightBoost) > LightTonemapOverlay.MinLightBoost;

        if (enabled)
        {
            if (!_overlays.HasOverlay<LightTonemapOverlay>())
                _overlays.AddOverlay(new LightTonemapOverlay());
        }
        else if (_overlays.HasOverlay<LightTonemapOverlay>())
        {
            _overlays.RemoveOverlay<LightTonemapOverlay>();
        }
    }
}
