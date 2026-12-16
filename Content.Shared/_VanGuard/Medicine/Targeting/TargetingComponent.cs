using Content.Shared._VanGuard.Medicine.Anatomy;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Targeting;

/// <summary>
///     The body part this entity currently has selected. Attacks and similar actions use the
///     actor's selection; local medical treatment uses the patient's selection as the requested
///     treatment zone.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TargetingComponent : Component
{
    /// <summary>
    ///     Currently selected part. For attacks, null means "no explicit selection" and the hit
    ///     is resolved by hit weights. For local medical treatment, null means the patient has no
    ///     requested zone and the most damaged part is treated.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<AnatomyPartPrototype>? Selected;

    /// <summary>
    ///     The body the selection belongs to, used to discard stale selections after species change.
    /// </summary>
    [DataField, AutoNetworkedField]
    public NetEntity? Body;
}
