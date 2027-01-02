using Content.Shared.CCVar;
using Content.Shared._VanGuard.CCVars;
using Robust.Shared.Configuration;

namespace Content.Client._VanGuard.Graphics;

/// <summary>
/// Applies and detects user-facing visual quality presets.
/// </summary>
public enum GraphicsQualityPreset : byte
{
    Performance = 0,
    Balanced = 1,
    Quality = 2,
    Custom = 3,
}

public static class GraphicsQualityPresets
{
    public const GraphicsQualityPreset Default = GraphicsQualityPreset.Balanced;

    public static void Apply(IConfigurationManager cfg, GraphicsQualityPreset preset)
    {
        switch (preset)
        {
            case GraphicsQualityPreset.Performance:
                cfg.SetCVar(CCVars.ParticleQuality, 0);
                cfg.SetCVar(CCVars.ParticleGlobalBudget, 1000);
                cfg.SetCVar(Robust.Shared.CVars.LightResolutionScale, 0.125f);
                cfg.SetCVar(Robust.Shared.CVars.LightSoftShadows, false);
                cfg.SetCVar(Robust.Shared.CVars.LightBlur, false);
                cfg.SetCVar(CCVars.AmbientOcclusion, false);
                cfg.SetCVar(CCVars.PostProcess, false);
                cfg.SetCVar(CCVars.ParallaxLowQuality, true);
                cfg.SetCVar(StarlightCCVars.GlobalIllumination, false);
                cfg.SetCVar(StarlightCCVars.Bloom, false);
                cfg.SetCVar(StarlightCCVars.FilmGrain, false);
                cfg.SetCVar(StarlightCCVars.ImpactEffects, false);
                cfg.SetCVar(StarlightCCVars.DustMotes, false);
                cfg.SetCVar(StarlightCCVars.HeatHaze, false);
                cfg.SetCVar(StarlightCCVars.FloorGloss, false);
                cfg.SetCVar(StarlightCCVars.TracesEnabled, false);
                break;
            case GraphicsQualityPreset.Balanced:
                cfg.SetCVar(CCVars.ParticleQuality, 2);
                cfg.SetCVar(CCVars.ParticleGlobalBudget, 4000);
                cfg.SetCVar(Robust.Shared.CVars.LightResolutionScale, 0.5f);
                cfg.SetCVar(Robust.Shared.CVars.LightSoftShadows, true);
                cfg.SetCVar(Robust.Shared.CVars.LightBlur, true);
                cfg.SetCVar(CCVars.AmbientOcclusion, false);
                cfg.SetCVar(CCVars.PostProcess, true);
                cfg.SetCVar(CCVars.ParallaxLowQuality, false);
                cfg.SetCVar(StarlightCCVars.GlobalIllumination, false);
                cfg.SetCVar(StarlightCCVars.Bloom, false);
                cfg.SetCVar(StarlightCCVars.FilmGrain, false);
                cfg.SetCVar(StarlightCCVars.ImpactEffects, true);
                cfg.SetCVar(StarlightCCVars.DustMotes, false);
                cfg.SetCVar(StarlightCCVars.HeatHaze, false);
                cfg.SetCVar(StarlightCCVars.FloorGloss, false);
                cfg.SetCVar(StarlightCCVars.TracesEnabled, true);
                break;
            case GraphicsQualityPreset.Quality:
                cfg.SetCVar(CCVars.ParticleQuality, 3);
                cfg.SetCVar(CCVars.ParticleGlobalBudget, 8000);
                cfg.SetCVar(Robust.Shared.CVars.LightResolutionScale, 1f);
                cfg.SetCVar(Robust.Shared.CVars.LightSoftShadows, true);
                cfg.SetCVar(Robust.Shared.CVars.LightBlur, true);
                cfg.SetCVar(CCVars.AmbientOcclusion, true);
                cfg.SetCVar(CCVars.PostProcess, true);
                cfg.SetCVar(CCVars.ParallaxLowQuality, false);
                cfg.SetCVar(StarlightCCVars.GlobalIllumination, true);
                cfg.SetCVar(StarlightCCVars.Bloom, true);
                cfg.SetCVar(StarlightCCVars.FilmGrain, true);
                cfg.SetCVar(StarlightCCVars.ImpactEffects, true);
                cfg.SetCVar(StarlightCCVars.DustMotes, true);
                cfg.SetCVar(StarlightCCVars.HeatHaze, true);
                cfg.SetCVar(StarlightCCVars.FloorGloss, true);
                cfg.SetCVar(StarlightCCVars.TracesEnabled, true);
                break;
        }
    }

    public static GraphicsQualityPreset Detect(IConfigurationManager cfg)
    {
        if (Matches(cfg, GraphicsQualityPreset.Performance))
            return GraphicsQualityPreset.Performance;
        if (Matches(cfg, GraphicsQualityPreset.Balanced))
            return GraphicsQualityPreset.Balanced;
        if (Matches(cfg, GraphicsQualityPreset.Quality))
            return GraphicsQualityPreset.Quality;
        return GraphicsQualityPreset.Custom;
    }

    private static bool Matches(IConfigurationManager cfg, GraphicsQualityPreset preset)
    {
        var performance = preset == GraphicsQualityPreset.Performance;
        var quality = preset == GraphicsQualityPreset.Quality;
        var particleQuality = performance ? 0 : quality ? 3 : 2;
        var budget = performance ? 1000 : quality ? 8000 : 4000;
        var lightScale = performance ? 0.125f : quality ? 1f : 0.5f;

        return cfg.GetCVar(CCVars.ParticleQuality) == particleQuality
               && cfg.GetCVar(CCVars.ParticleGlobalBudget) == budget
               && MathF.Abs(cfg.GetCVar(Robust.Shared.CVars.LightResolutionScale) - lightScale) < 0.001f
               && cfg.GetCVar(Robust.Shared.CVars.LightSoftShadows) == !performance
               && cfg.GetCVar(Robust.Shared.CVars.LightBlur) == !performance
               && cfg.GetCVar(CCVars.AmbientOcclusion) == quality
               && cfg.GetCVar(CCVars.PostProcess) == !performance
               && cfg.GetCVar(CCVars.ParallaxLowQuality) == performance
               && cfg.GetCVar(StarlightCCVars.GlobalIllumination) == quality
               && cfg.GetCVar(StarlightCCVars.Bloom) == quality
               && cfg.GetCVar(StarlightCCVars.FilmGrain) == quality
               && cfg.GetCVar(StarlightCCVars.ImpactEffects) == !performance
               && cfg.GetCVar(StarlightCCVars.DustMotes) == quality
               && cfg.GetCVar(StarlightCCVars.HeatHaze) == quality
               && cfg.GetCVar(StarlightCCVars.FloorGloss) == quality
               && cfg.GetCVar(StarlightCCVars.TracesEnabled) == !performance;
    }
}
