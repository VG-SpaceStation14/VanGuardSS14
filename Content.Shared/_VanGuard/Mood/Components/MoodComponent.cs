using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     Server-authoritative mood state for one mob. The client only receives the alert and on-demand chat output,
///     not this component's effect list.
/// </summary>
[RegisterComponent]
public sealed partial class MoodComponent : Component
{
    [DataField]
    public ProtoId<MoodProfilePrototype> Profile = "VGMoodProfileDefault";

    [ViewVariables]
    public float CurrentValue;

    [ViewVariables]
    public int CurrentBand;

    [ViewVariables]
    public bool IsInitialized;

    [ViewVariables(VVAccess.ReadOnly)]
    public Dictionary<ProtoId<MoodCategoryPrototype>, MoodEffectEntry> Effects = new();
}

/// <summary>
///     Runtime instance of one active mood effect. Instances are intentionally not persisted:
///     after a map load, a revive or a clone, factor systems re-evaluate the current conditions.
/// </summary>
public sealed class MoodEffectEntry
{
    public ProtoId<MoodEffectPrototype> Effect;
    public float Scale = 1f;
    public TimeSpan? ExpiresAt;
}
