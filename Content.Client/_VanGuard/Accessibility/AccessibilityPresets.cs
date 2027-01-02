using Content.Shared.CCVar;
using Content.Shared._VanGuard.CCVars;
using Robust.Shared.Configuration;

namespace Content.Client._VanGuard.Accessibility;

/// <summary>
/// Applies convenience presets for common photosensitivity and motion-sensitivity needs.
/// Individual accessibility settings remain available and can be changed afterwards.
/// </summary>
public static class AccessibilityPresets
{
    public static void ApplyReducedMotion(IConfigurationManager cfg)
    {
        cfg.SetCVar(CCVars.ReducedMotion, true);
        cfg.SetCVar(CCVars.ScreenShakeIntensity, 0.25f);
        cfg.SetCVar(CCVars.DisableBlurryVision, true);
        cfg.SetCVar(CCVars.DisableDrunkOverlay, true);
        cfg.SetCVar(CCVars.DisableHeatDistortion, true);
        cfg.SetCVar(CCVars.DisableRainbowOverlay, true);
        cfg.SetCVar(CCVars.DisableSinguloWarp, true);
    }

    public static void ApplyPhotosensitive(IConfigurationManager cfg)
    {
        ApplyReducedMotion(cfg);
        cfg.SetCVar(CCVars.ScreenShakeIntensity, 0f);
        cfg.SetCVar(CCVars.DisableAiStatic, true);
        cfg.SetCVar(CCVars.DisableFlashEffect, true);
        cfg.SetCVar(CCVars.DisableNightVisionNoise, true);
        cfg.SetCVar(StarlightCCVars.ImpactEffects, false);
        cfg.SetCVar(StarlightCCVars.Bloom, false);
        cfg.SetCVar(StarlightCCVars.FilmGrain, false);
        cfg.SetCVar(StarlightCCVars.HeatHaze, false);
    }
}
