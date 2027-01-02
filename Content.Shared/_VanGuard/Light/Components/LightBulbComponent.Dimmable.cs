// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Light.Components;

public sealed partial class LightBulbComponent
{
    /// <summary>
    /// Is this light dimmed by alert levels? Bulbs that aren't stay on as emergency lighting.
    /// Night lighting dims every bulb regardless.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Dimmable = true;
}
