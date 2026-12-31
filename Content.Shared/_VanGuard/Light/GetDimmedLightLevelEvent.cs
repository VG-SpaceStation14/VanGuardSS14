// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
﻿using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Light;

[Serializable, NetSerializable]
public sealed class GetDimmedLightLevelEvent : EntityEventArgs
{
    /// <summary>
    /// Relates to how bright the light produced is.
    /// </summary>
    public float LightEnergy { get; set; }

    /// <summary>
    /// The maximum radius of the point light source this light produces.
    /// </summary>
    public float LightRadius { get; set; }

    /// <summary>
    /// The amount of power used by the light when it's active.
    /// </summary>
    public float PowerUse { get; set; }

    /// <summary>
    /// The color of the light.
    /// </summary>
    public Color Color { get; set; }

    /// <summary>
    /// Whether the bulb is dimmed by alert levels.
    /// </summary>
    public bool Dimmable { get; }

    public GetDimmedLightLevelEvent(float lightEnergy, float lightRadius, float powerUse, Color color, bool dimmable)
    {
        LightEnergy = lightEnergy;
        LightRadius = lightRadius;
        PowerUse = powerUse;
        Color = color;
        Dimmable = dimmable;
    }
}
