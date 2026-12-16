using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Medicine.Targeting;

/// <summary>
///     Sent by the client when the player clicks a zone on the targeting widget.
/// </summary>
[Serializable, NetSerializable]
public sealed class SelectTargetPartEvent : EntityEventArgs
{
    public readonly string Part;

    public SelectTargetPartEvent(string part)
    {
        Part = part;
    }
}
