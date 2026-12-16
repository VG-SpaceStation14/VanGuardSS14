using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Marks a mob as having a localized anatomy and stores the bookkeeping needed to keep body
///     damage and part damage in sync.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MedicalAnatomyComponent : Component
{
    /// <summary>
    ///     The anatomy profile currently applied.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<AnatomyProfilePrototype>? Profile;

    /// <summary>
    ///     Localized damage on the body that is not attributed to any existing part (direct
    ///     SetDamage calls, damage taken while a part was missing, damage transferred on severing).
    /// </summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier Unattributed = new();

    /// <summary>
    ///     Species the current model was built for, used to rebuild after profile load or a
    ///     species change.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? AppliedSpecies;

    /// <summary>
    ///     Sprite data of the parts that are currently missing from the body. Kept on the body so
    ///     the client can mask clothing over the empty limb even when the severed organ itself is
    ///     outside the client's PVS, and so the diagnostics can list missing limbs.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<AnatomyPartPrototype>, PrototypeLayerData> SeveredVisuals = new();

    /// <summary>
    ///     Server-side cache of part prototype to organ entity. Rebuilt from the body organs.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<AnatomyPartPrototype>, EntityUid> Parts = new();

    /// <summary>
    ///     Server-side flag guarding against recursive initialization.
    /// </summary>
    [ViewVariables]
    public bool Initializing;
}
