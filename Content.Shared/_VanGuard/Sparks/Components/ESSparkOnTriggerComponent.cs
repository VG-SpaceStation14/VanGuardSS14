// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Sparks.Components;

/// <summary>
/// An entity that sparks when triggered
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ESSparksSystem))]
public sealed partial class ESSparkOnTriggerComponent : ESBaseSparkConfigurationComponent;
