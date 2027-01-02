// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Item.ItemToggle.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Sparks.Components;

/// <summary>
/// An entity with <see cref="ItemToggleComponent"/> that sparks when toggled
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ESSparksSystem))]
public sealed partial class ESSparkOnItemToggleComponent : ESBaseSparkConfigurationComponent
{
    /// <summary>
    /// If true, sparks will occur when the item is toggled ON.
    /// If false, sparks will occur when the item is toggled OFF.
    /// </summary>
    /// <remarks>
    /// There is no third option.
    /// </remarks>
    [DataField]
    public bool ActivatedSpark = true;
}
