using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Tools;

/// <summary>
/// Tells clients to stop a welding particle emitter when its do-after ends or is interrupted.
/// </summary>
[Serializable, NetSerializable]
public sealed class StoppedWeldingSparksEvent : EntityEventArgs
{
    public int Id { get; }

    public StoppedWeldingSparksEvent(int id)
    {
        Id = id;
    }
}
