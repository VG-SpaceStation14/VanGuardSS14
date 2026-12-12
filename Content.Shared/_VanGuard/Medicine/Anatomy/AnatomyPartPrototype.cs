using System.Numerics;
using Content.Shared.Body;
using Content.Shared.Humanoid;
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
    ///     Position of the part on the damage doll canvas, in canvas units.
    /// </summary>
    [DataField]
    public Vector2 DollOffset;

    /// <summary>
    ///     Size of the part on the damage doll canvas, in canvas units.
    /// </summary>
    [DataField]
    public Vector2 DollSize = new(8f, 8f);

    /// <summary>
    ///     Draw order on the damage doll. Lower layers are drawn first.
    /// </summary>
    [DataField]
    public int DollLayer;

    /// <summary>
    ///     Base color of the part on the damage doll.
    /// </summary>
    [DataField]
    public Color DollColor = Color.FromHex("#6b7280");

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

    public float GetSeverAt()
    {
        return SeverAt > 0f ? SeverAt : MaxIntegrity;
    }
}
