// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.Light;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Light.EntitySystems;

public abstract partial class SharedPoweredLightSystem
{
    [SubscribeLocalEvent]
    private void OnGetDimmedLightLevel(EntityUid uid, AlertLevelDimmedLightComponent component, GetDimmedLightLevelEvent args)
    {
        if (!args.Dimmable)
            return;

        args.LightEnergy *= component.LightEnergyMultiplier;
        args.PowerUse *= component.LightEnergyMultiplier;
    }
}
