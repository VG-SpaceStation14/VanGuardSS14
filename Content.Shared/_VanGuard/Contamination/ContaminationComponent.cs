namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Tracks grime on an entity: the stuff that makes it look and smell dirty.
/// </summary>
/// <remarks>
/// Deliberately independent from <see cref="Content.Shared._VanGuard.Wetness.WetnessComponent"/> and
/// from bleeding. Contamination does not dry out on its own; it has to be washed off with water,
/// space cleaner or soap. The stain colour is kept so that future visuals (and examine text) can
/// tell blood stains from oil stains.
/// </remarks>
[RegisterComponent]
public sealed partial class ContaminationComponent : Component
{
    /// <summary>
    /// Contamination level at which the entity is completely filthy.
    /// </summary>
    public const float MaxLevel = 1f;

    /// <summary>
    /// Current contamination, from 0 to <see cref="MaxLevel"/>.
    /// </summary>
    [DataField]
    public float Level;

    /// <summary>
    /// Dominant colour of the stains on this entity.
    /// </summary>
    [DataField]
    public Color StainColor = Color.Gray;

    /// <summary>
    /// Contamination gained per unit of staining reagent that touches the entity.
    /// </summary>
    [DataField]
    public float ContaminationPerUnit = 0.03f;

    /// <summary>
    /// Contamination removed per unit of water or cleaner that touches the entity.
    /// </summary>
    [DataField]
    public float WashPerUnit = 0.05f;

    /// <summary>
    /// Upper bound for a single contact, so that a large spill does not cover the entity instantly.
    /// </summary>
    [DataField]
    public float MaxPickupPerContact = 0.35f;
}
