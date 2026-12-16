using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Blood;

/// <summary>
///     A bag of blood that can be transfused into a patient. Single use: it carries a fixed volume
///     of blood which is consumed on transfusion.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BloodPackComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<BloodTypePrototype> BloodType;

    /// <summary>
    ///     Total volume the bag can hold.
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 Volume = 100;

    /// <summary>
    ///     Remaining volume in the bag.
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 Remaining = 100;

    /// <summary>
    ///     How much blood is transferred per transfusion.
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 TransferAmount = 50;

    /// <summary>
    ///     How long the transfusion takes.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);
}
