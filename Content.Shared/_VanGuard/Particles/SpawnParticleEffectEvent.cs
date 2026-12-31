using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Particles;

/// <summary>
/// Tells nearby clients to spawn one or more one-shot particle bursts at a world position.
/// </summary>
[Serializable, NetSerializable]
public sealed class SpawnParticleEffectEvent : EntityEventArgs
{
    public ProtoId<ParticleEffectPrototype> Effect { get; }
    public MapCoordinates Coordinates { get; }
    public int Count { get; }
    public float MinSpeed { get; }
    public float MaxSpeed { get; }

    public SpawnParticleEffectEvent(
        ProtoId<ParticleEffectPrototype> effect,
        MapCoordinates coordinates,
        int count,
        float minSpeed,
        float maxSpeed)
    {
        Effect = effect;
        Coordinates = coordinates;
        Count = count;
        MinSpeed = minSpeed;
        MaxSpeed = maxSpeed;
    }
}
