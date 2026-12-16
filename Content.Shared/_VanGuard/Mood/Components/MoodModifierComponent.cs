namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     Scales positive and negative mood contributions. Traits and species can add this
///     component to model temperament without introducing a separate personality system.
/// </summary>
[RegisterComponent]
public sealed partial class MoodModifierComponent : Component
{
    [DataField]
    public float PositiveMultiplier = 1f;

    [DataField]
    public float NegativeMultiplier = 1f;
}
