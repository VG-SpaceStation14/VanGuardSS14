using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
using Robust.Shared.Audio;

namespace Content.Shared._VanGuard.Medicine.Surgery;

/// <summary>
///     A kind of surgical instrument.
/// </summary>
[Prototype("vgSurgeryToolKind")]
public sealed partial class SurgeryToolKindPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>RSI path used for the medical-item icon in the surgery UI.</summary>
    [DataField]
    public string? IconRsi;

    /// <summary>RSI state used for the medical-item icon in the surgery UI.</summary>
    [DataField]
    public string? IconState;
}

/// <summary>
///     Marks an item as a surgical tool of a specific kind.
/// </summary>
[RegisterComponent]
public sealed partial class VGSurgeryToolComponent : Component
{
    [DataField(required: true)]
    public ProtoId<SurgeryToolKindPrototype> Kind;

    /// <summary>
    ///     Multiplier applied to step duration. Lower is faster.
    /// </summary>
    [DataField]
    public float Speed = 1f;

    [DataField]
    public SoundSpecifier? StartSound;

    [DataField]
    public SoundSpecifier? EndSound;

    /// <summary>
    ///     How many units of a stack item are consumed after a successful step. Zero means the tool
    ///     is reusable. Used by the medical thread so a stack of suture is spent like a consumable.
    /// </summary>
    [DataField]
    public int ConsumeStack;

    /// <summary>
    ///     Whether using this item on a patient opens the surgery window. Healing items that are
    ///     also surgical tools disable this so ordinary treatment keeps working.
    /// </summary>
    [DataField]
    public bool OpensSurgeryWindow = true;
}

/// <summary>
///     A single irreversible step inside a surgical procedure.
/// </summary>
[Prototype("vgSurgeryStep")]
public sealed partial class SurgeryStepPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public ProtoId<SurgeryToolKindPrototype>? Tool;

    [DataField]
    public float Duration = 2f;

    /// <summary>
    ///     States that must be present on the part before this step can start.
    /// </summary>
    [DataField]
    public SurgeryStateFlags RequiredStates;

    /// <summary>
    ///     States that must not be present on the part.
    /// </summary>
    [DataField]
    public SurgeryStateFlags BlockedStates;

    /// <summary>
    ///     Repeat this step while its healing effects still have damage to remove.
    /// </summary>
    [DataField]
    public bool Repeatable;

    /// <summary>
    ///     Effects applied when the step completes.
    /// </summary>
    [DataField]
    public List<ProtoId<SurgeryEffectPrototype>> Effects = new();

    /// <summary>
    ///     Inventory slot flags that must not hold any clothing for this step to run. Empty by
    ///     default; the combined step and body part flags determine which slots must be empty.
    /// </summary>
    [DataField]
    public SlotFlags RequiredUncoveredSlots = SlotFlags.NONE;
}

/// <summary>
///     A surgical procedure performed on one body part.
/// </summary>
[Prototype("vgSurgeryProcedure")]
public sealed partial class SurgeryProcedurePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Priority;

    /// <summary>
    ///     Parts this procedure can target. Empty means any part.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AnatomyPartPrototype>> TargetParts = new();

    /// <summary>
    ///     Whether the procedure targets a part that is currently severed from the body.
    /// </summary>
    [DataField]
    public bool RequiresSevered;

    /// <summary>
    ///     Whether the procedure is only available when the part is still attached.
    /// </summary>
    [DataField]
    public bool RequiresAttached = true;

    /// <summary>Internal organ category involved in the procedure.</summary>
    [DataField]
    public ProtoId<OrganCategoryPrototype>? OrganCategory;

    /// <summary>The procedure is only available when that organ is inside the target part.</summary>
    [DataField]
    public bool RequiresOrganPresent;

    /// <summary>The procedure is only available when the surgeon holds that organ.</summary>
    [DataField]
    public bool RequiresHeldOrgan;

    /// <summary>The procedure is only listed while the part is actively bleeding.</summary>
    [DataField]
    public bool RequiresBleeding;

    /// <summary>The procedure is only listed while the part has a fracture.</summary>
    [DataField]
    public bool RequiresFractured;

    /// <summary>The procedure is only listed while the part has localized damage.</summary>
    [DataField]
    public bool RequiresDamaged;

    /// <summary>The procedure is only listed while any attached part has localized damage.</summary>
    [DataField]
    public bool RequiresAnyPartDamaged;

    /// <summary>Damage group the procedure is meant to treat (Brute/Burn).</summary>
    [DataField]
    public ProtoId<DamageGroupPrototype>? RequiredDamageGroup;

    /// <summary>
    ///     For attach procedures: the limb that is missing and will be attached at this parent part.
    /// </summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype>? AttachPart;

    [DataField]
    public List<ProtoId<SurgeryStepPrototype>> Steps = new();
}

/// <summary>
///     The kind of an effect applied by a surgical step.
/// </summary>
public enum SurgeryEffectKind : byte
{
    /// <summary>Heals localized damage; the amount is read from <see cref="SurgeryEffectPrototype.Damage"/>.</summary>
    TendWounds,
    /// <summary>Removes bleeding from the part.</summary>
    StopBleeding,
    /// <summary>Deals localized damage; the amount is read from <see cref="SurgeryEffectPrototype.Damage"/>.</summary>
    Damage,
    /// <summary>Adds and removes surgical states.</summary>
    SetStates,
    /// <summary>Severs the part from the body.</summary>
    SeverPart,
    /// <summary>Plays an emote on the patient.</summary>
    Emote,
    /// <summary>Adds bleeding to the part and throws blood splatter.</summary>
    Bleed,
    /// <summary>Removes blood volume directly.</summary>
    BloodLoss,
    /// <summary>Removes an internal organ from the part.</summary>
    RemoveOrgan,
    /// <summary>Inserts a held internal organ into the part.</summary>
    InsertOrgan,
    /// <summary>Clears a fracture with a bone setter.</summary>
    SetFracture,
    /// <summary>Attaches a missing limb to the target parent part.</summary>
    AttachLimb,
}

/// <summary>
///     A single effect of a surgical step.
/// </summary>
[Prototype("vgSurgeryEffect")]
public sealed partial class SurgeryEffectPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public SurgeryEffectKind Kind;

    [DataField]
    public DamageSpecifier Damage = new();

    [DataField]
    public SurgeryStateFlags AddStates;

    [DataField]
    public SurgeryStateFlags RemoveStates;

    /// <summary>
    ///     Amount of bleeding added to the part (<see cref="SurgeryEffectKind.Bleed"/>) or blood
    ///     volume removed (<see cref="SurgeryEffectKind.BloodLoss"/>).
    /// </summary>
    [DataField]
    public float BleedAmount;

    [DataField]
    public string? Emote;

    /// <summary>Apply a tending/stop-bleeding effect to every attached part.</summary>
    [DataField]
    public bool AllParts;

    /// <summary>For attach effects: the limb being attached.</summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype>? AttachPart;

    /// <summary>Organ category for <see cref="SurgeryEffectKind.RemoveOrgan"/> and InsertOrgan.</summary>
    [DataField]
    public ProtoId<OrganCategoryPrototype>? Organ;
}
