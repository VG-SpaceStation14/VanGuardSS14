using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     A slot that can hold at most one active mood effect. Sources with the same category
///     replace or refresh each other instead of stacking.
/// </summary>
[Prototype("vgMoodCategory")]
public sealed partial class MoodCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;
}
