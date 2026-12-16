using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     One declarative contribution to a mob's mood. Conditions that decide when the effect
///     should exist live in the factor systems, not in this prototype.
/// </summary>
[Prototype("vgMoodEffect")]
public sealed partial class MoodEffectPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    ///     The effect replaces any other effect in the same category.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<MoodCategoryPrototype> Category;

    [DataField(required: true)]
    public float MoodChange;

    /// <summary>
    ///     How long the effect stays active after being applied. Zero means until explicitly removed.
    /// </summary>
    [DataField]
    public TimeSpan Timeout = TimeSpan.Zero;

    /// <summary>
    ///     Hidden effects still contribute to the value but are not listed in the player-facing breakdown.
    ///     New content should avoid hidden factors unless there is a deliberate reason for them.
    /// </summary>
    [DataField]
    public bool Hidden;
}
