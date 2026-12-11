using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Lathe;

/// <summary>
/// Serialized state of a painted lathe. Unlike Appearance data this survives map saving and loading.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class LatheStripePaintedComponent : Component
{
    /// <summary>
    /// The skin prototype currently applied, or null for the basic lathe.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? Style;

    /// <summary>
    /// The basic lathe prototype this skin belongs to (Autolathe or Protolathe).
    /// </summary>
    [DataField]
    public EntProtoId? BaseStyle;

    /// <summary>
    /// Set when somebody renamed the lathe by hand, so painting must not touch the name.
    /// </summary>
    [DataField]
    public bool CustomName;

    /// <summary>
    /// The name our paint logic last applied. A different name means a manual rename.
    /// </summary>
    [DataField]
    public string? AppliedName;
}
