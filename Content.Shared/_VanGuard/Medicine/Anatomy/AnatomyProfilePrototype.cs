using System.Numerics;
using Content.Shared.Body;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Describes the anatomy layout used by a group of species: which extra parts are grown on
///     spawn, which damage types are localized and how large the client widgets are.
/// </summary>
[Prototype("vgAnatomyProfile")]
public sealed partial class AnatomyProfilePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Species that use this profile. Empty means the fallback profile for every humanoid.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>
    ///     Damage types stored on body parts. All other damage types stay on the body only.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<DamageTypePrototype>> LocalizedTypes = new()
    {
        "Blunt", "Slash", "Piercing", "Heat", "Shock", "Cold", "Caustic",
    };

    /// <summary>
    ///     Extra parts grown on spawn when the body does not already contain the matching organ.
    /// </summary>
    [DataField]
    public List<AnatomyAugmentEntry> Augments = new();

    /// <summary>
    ///     Size of the damage doll canvas in canvas units.
    /// </summary>
    [DataField]
    public Vector2 DollCanvas = new(64f, 96f);

    /// <summary>
    ///     Size of the targeting widget canvas in canvas units.
    /// </summary>
    [DataField]
    public Vector2 TargetCanvas = new(96f, 96f);

    /// <summary>
    ///     Part that receives a hit when the origin has no valid selection.
    /// </summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype> DefaultPart = "Torso";

    /// <summary>
    ///     Bleed rate added per point of localized damage. Separate coefficients per damage type.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<DamageTypePrototype>, float> BleedPerDamage = new()
    {
        { "Slash", 0.09f },
        { "Piercing", 0.075f },
        { "Blunt", 0.025f },
        { "Heat", 0.01f },
    };

    /// <summary>
    ///     How fast part bleed rates decay per second on their own.
    /// </summary>
    [DataField]
    public float BleedDecayPerSecond = 0.02f;
}

/// <summary>
///     A body part grown on spawn for a subset of species, for example a tail or wings.
/// </summary>
[DataDefinition]
public sealed partial class AnatomyAugmentEntry
{
    /// <summary>
    ///     Organ category of the grown organ. Used to avoid growing duplicates.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category;

    /// <summary>
    ///     Organ prototype to spawn and insert.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Organ;

    /// <summary>
    ///     Part the organ is attached to. Defaults to the torso.
    /// </summary>
    [DataField]
    public ProtoId<AnatomyPartPrototype>? AttachTo;

    /// <summary>
    ///     Species that grow this part. Empty means every species using the profile.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> Species = new();
}
