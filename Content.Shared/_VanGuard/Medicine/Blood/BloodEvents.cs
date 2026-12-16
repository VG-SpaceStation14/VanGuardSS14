using Content.Shared.DoAfter;
using Robust.Shared.Serialization;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Blood;

/// <summary>
///     Raised on a body after blood has been transfused into it.
/// </summary>
[ByRefEvent]
public readonly record struct BloodTransfusedEvent(
    EntityUid Body,
    ProtoId<BloodTypePrototype> BloodType,
    FixedPoint2 Amount,
    bool Compatible);

/// <summary>
///     Do-after event for a transfusion. The pack is available as <see cref="DoAfterEvent.Used"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BloodTransfusionDoAfterEvent : DoAfterEvent
{
    public override DoAfterEvent Clone()
    {
        return new BloodTransfusionDoAfterEvent();
    }
}
