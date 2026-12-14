using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Localized health and condition of a single body part. Lives on the organ entity that
///     represents the part.
/// </summary>
/// <remarks>
///     Keeping the state on the organ means it travels with the part when it is severed,
///     transplanted or dropped, and it avoids a second "body part" entity.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class MedicalPartComponent : Component
{
    /// <summary>
    ///     The anatomical part this organ represents.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<AnatomyPartPrototype> Part;

    /// <summary>
    ///     Accumulated localized damage.
    /// </summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier Damage = new();

    /// <summary>
    ///     Cached current integrity, replicated for client widgets.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Integrity;

    /// <summary>
    ///     Cached maximum integrity, replicated for client widgets.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxIntegrity = 100f;

    /// <summary>
    ///     Current bleeding rate contributed by this part.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BleedRate;

    /// <summary>
    ///     Whether bleeding from this part is suppressed by a bandage or tourniquet.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool BleedSuppressed;

    /// <summary>
    ///     Whether the part has been severed from its body.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Severed;

    /// <summary>
    ///     A broken bone. Blunt trauma causes it; a bone setter fixes it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Fractured;

    /// <summary>
    ///     Colour of the severed limb, copied from the body (skin or tail/wing marking colour).
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color? SeveredColor;

    /// <summary>
    ///     Persistent surgical state of the part.
    /// </summary>
    [DataField, AutoNetworkedField]
    public SurgeryStateFlags SurgeryState;

    /// <summary>
    ///     Markings that were removed from the body when the part was severed, so they can be
    ///     restored on reattachment.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<HumanoidVisualLayers, List<Marking>> SeveredMarkings = new();
}

/// <summary>
///     Surgical states of a body part. These are physical states of the body, not operation
///     progress: they persist after a surgery is cancelled and are visible to diagnostics.
/// </summary>
[Flags]
public enum SurgeryStateFlags : ushort
{
    None = 0,
    SkinCut = 1 << 0,
    SkinOpen = 1 << 1,
    VesselsClamped = 1 << 2,
    VesselsCut = 1 << 3,
    BoneSawed = 1 << 4,
    BoneDrilled = 1 << 5,
    OrgansCut = 1 << 6,
    CavityOpen = 1 << 7,
}
