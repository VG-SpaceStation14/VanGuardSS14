// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;
using Robust.Shared.Spawners;

namespace Content.Shared._VanGuard.Sparks.Components;

/// <summary>
/// An entity with <see cref="TimedDespawnComponent"/> or <see cref="ESTimedDespawnComponent"/> that sparks when it despawns.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ESSparksSystem))]
public sealed partial class ESSparkOnDespawnComponent : ESBaseSparkConfigurationComponent;
