using System.Numerics;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Describes one anatomical part of a body: how it maps to an organ, how it takes damage,
///     where it sits on the damage doll and on the targeting widget.
/// </summary>
/// <remarks>
///     Parts are pure data. Adding a new part (tail, wing, extra limb) never requires changing
///     medical code: define an <see cref="OrganCategoryPrototype"/>, an organ prototype with that
///     category, and a <c>vgAnatomyPart</c> entry.
/// </remarks>
[Prototype("vgAnatomyPart")]
public sealed partial class AnatomyPartPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     The organ category that represents this part inside a body.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category;

    /// <summary>
    ///     Parent part used for movement, visual ancestry and default fallback chains.
    /// </summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype>? Parent;

    /// <summary>
    ///     Part that receives damage and targeting when this part is missing.
    /// </summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype>? Fallback;

    /// <summary>
    ///     Relative weight used when a hit is not aimed at a specific part. Zero means the part can
    ///     only be hit when explicitly targeted.
    /// </summary>
    [DataField]
    public int HitWeight = 10;

    /// <summary>
    ///     Maximum amount of localized damage the part can take before it is destroyed.
    /// </summary>
    [DataField]
    public float MaxIntegrity = 100f;

    /// <summary>
    ///     Localized damage at which the part is severed. Zero means <see cref="MaxIntegrity"/>.
    /// </summary>
    [DataField]
    public float SeverAt;

    /// <summary>
    ///     Whether the part can be severed from the body.
    /// </summary>
    [DataField]
    public bool Severable = true;

    /// <summary>
    ///     Chance for a destroyed limb to be torn off by sharp damage. A limb must be at zero
    ///     integrity first; surgery is still the reliable way to amputate.
    /// </summary>
    [DataField]
    public float DismemberChance = 0.25f;

    /// <summary>
    ///     Whether damage to the part causes bleeding.
    /// </summary>
    [DataField]
    public bool Bleedable = true;

    /// <summary>
    ///     Multiplier applied to localized damage before the global damage pipeline runs.
    /// </summary>
    [DataField]
    public float DamageMultiplier = 1f;

    /// <summary>
    ///     Whether destroying this part is immediately life threatening.
    /// </summary>
    [DataField]
    public bool Vital;

    /// <summary>
    ///     Humanoid visual layer that renders this part as a marking on another organ (for example
    ///     a tail painted on the torso). When set, the layer is removed from the body while the part
    ///     is severed and restored on reattachment.
    /// </summary>
    [DataField]
    public HumanoidVisualLayers? MarkingLayer;

    /// <summary>
    ///     State prefix in the sprite doll RSI (for example "chest", "l_arm", "tail", "wing").
    ///     Damage levels append 0-5 and bleeding appends "_b".
    /// </summary>
    [DataField]
    public string? DollState;

    /// <summary>
    ///     Species-specific state prefix overrides, used where the same part has different art
    ///     (for example tails: vulptail, tajtail, sogtail, voxtail).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<SpeciesPrototype>, string> SpeciesDollStates = new();

    /// <summary>
    ///     Additional doll states painted in the same layer, for art split across states
    ///     (for example the torso also paints the groin).
    /// </summary>
    [DataField]
    public List<string> ExtraDollStates = new();

    /// <summary>
    ///     State prefix in the targeting widget RSI. Defaults to <see cref="DollState"/> when null;
    ///     tails use the generic "tail" highlight while their doll art is species-specific.
    /// </summary>
    [DataField]
    public string? TargetState;

    /// <summary>
    ///     Draw order on the doll. Lower layers are drawn first.
    /// </summary>
    [DataField]
    public int DollLayer;

    /// <summary>
    ///     Whether the targeting doll may select this part even when the body does not have the
    ///     organ. Such a selection falls back through Parent/Fallback for damage resolution.
    ///     Tail and wing are selectable this way because their art can exist as markings without
    ///     a medical organ (for example a sponsor tail on a human).
    /// </summary>
    [DataField]
    public bool SelectableWhenAbsent;

    /// <summary>
    ///     Position of the hover zone on the targeting widget canvas, in canvas units.
    /// </summary>
    [DataField]
    public Vector2 TargetOffset;

    /// <summary>
    ///     Size of the hover zone on the targeting widget canvas, in canvas units.
    /// </summary>
    [DataField]
    public Vector2 TargetSize = new(8f, 8f);

    /// <summary>
    ///     Order in diagnostic lists (examine health, health analyzer, health doll report). Lower
    ///     first; equal values fall back to the prototype id.
    /// </summary>
    [DataField]
    public int DisplayOrder;

    /// <summary>
    ///     Inventory slot flags that must be empty for a surgical step targeting this part. The
    ///     step's own flags are unioned with these at validation time, so a step targeting the
    ///     torso cannot run while outerClothing, INNERCLOTHING (jumpsuit) or any other covering
    ///     slot declared here holds an item.
    /// </summary>
    [DataField]
    public SlotFlags RequiredUncoveredSlots = SlotFlags.NONE;

    public float GetSeverAt()
    {
        return SeverAt > 0f ? SeverAt : MaxIntegrity;
    }
}
