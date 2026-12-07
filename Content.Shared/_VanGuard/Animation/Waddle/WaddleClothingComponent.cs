using System.Numerics;

namespace Content.Shared._VanGuard.Animation.Waddle;

/// <summary>
/// Gives the wearer a <see cref="WaddleAnimationComponent"/> while this item is equipped.
/// Unset fields keep the wearer's current values.
/// </summary>
[RegisterComponent]
public sealed partial class WaddleClothingComponent : Component
{
    [DataField]
    public TimeSpan? StepDuration;

    [DataField]
    public float? Tilt;

    [DataField]
    public Vector2? Hop;
}
