using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Blood;

/// <summary>
///     The blood type of a mob.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BloodTypeComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<BloodTypePrototype>? Type;
}
