using Content.Shared._VanGuard.Particles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Tools;

/// <summary>
/// Tells clients to animate a welding spark effect between two entities for the duration of a do-after.
/// </summary>
[Serializable, NetSerializable]
public sealed class SpawnedWeldingSparksEvent : EntityEventArgs
{
    public NetEntity ToolTarget { get; }
    public ProtoId<ParticleEffectPrototype> Effect { get; }
    public TimeSpan Lifetime { get; }
    public int Id { get; }

    public SpawnedWeldingSparksEvent(NetEntity toolTarget, ProtoId<ParticleEffectPrototype> effect, TimeSpan lifetime, int id)
    {
        ToolTarget = toolTarget;
        Effect = effect;
        Lifetime = lifetime;
        Id = id;
    }
}
