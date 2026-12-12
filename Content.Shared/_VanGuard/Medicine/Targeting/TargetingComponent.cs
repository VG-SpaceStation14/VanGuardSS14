using Content.Shared._VanGuard.Medicine.Anatomy;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Targeting;

/// <summary>
///     The body part the entity is currently aiming at. This is an intention of the attacker,
///     not a property of the victim.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TargetingComponent : Component
{
    /// <summary>
    ///     Currently selected part. Null means "no explicit selection" and the hit is resolved
    ///     by hit weights.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<AnatomyPartPrototype>? Selected;

    /// <summary>
    ///     The body the selection belongs to, used to discard stale selections after species change.
    /// </summary>
    [DataField, AutoNetworkedField]
    public NetEntity? Body;
}
