// Copyright (c) 2017-2026 Space Wizards Federation; 2024-2026 Starlight
// Source: Forky Station (funky-station/forky-station), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Particles;

/// <summary>
/// Spawns a particle effect on this entity when it initializes.
/// </summary>
[RegisterComponent]
public sealed partial class ParticleEffectEmitterComponent : Component
{
    /// <summary>The particle effect to emit.</summary>
    [DataField(required: true)]
    public ProtoId<ParticleEffectPrototype> Effect;

    /// <summary>
    /// Optional color tint applied to every particle of this emitter.
    /// Multiplied on top of the prototype colors; null leaves colors unchanged.
    /// </summary>
    [DataField]
    public Color? ColorOverride;

    /// <summary>
    /// Starting intensity multiplier (0–1+). Scales emission rate and particle size.
    /// 1.0 = normal.
    /// </summary>
    [DataField]
    public float Intensity = 1f;

    /// <summary>
    /// Local-space offset applied to the spawn origin of this emitter.
    /// Useful for shifting the effect away from the entity's anchor point.
    /// </summary>
    [DataField]
    public Vector2 SpawnOffset;
}
