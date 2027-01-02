// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Projectiles;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Sparks.Components;

/// <summary>
/// An entity with <see cref="ProjectileComponent"/> that sparks when hitting something
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ESSparksSystem))]
public sealed partial class ESSparkOnProjectileHitComponent : ESBaseSparkConfigurationComponent;
