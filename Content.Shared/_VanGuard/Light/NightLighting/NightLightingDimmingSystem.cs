// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
namespace Content.Shared._VanGuard.Light.NightLighting;

/// <summary>
/// Applies the night profile to lights carrying <see cref="NightLightingDimmedComponent"/>.
/// </summary>
public sealed partial class NightLightingDimmingSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnGetDimmedLightLevel(EntityUid uid, NightLightingDimmedComponent comp, GetDimmedLightLevelEvent args)
    {
        args.LightEnergy *= comp.EnergyMultiplier;
        args.LightRadius *= comp.RadiusMultiplier;
        args.PowerUse *= comp.PowerMultiplier;
        args.Color *= comp.Tint;
    }
}
