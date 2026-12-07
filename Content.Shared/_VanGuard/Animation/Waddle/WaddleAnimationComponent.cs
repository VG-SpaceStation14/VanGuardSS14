using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Animation.Waddle;

/// <summary>
/// Makes the entity rock and hop while it walks, with an alternating tilt on every step.
/// The visual part is driven on the client by the distance actually travelled.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, true)]
public sealed partial class WaddleAnimationComponent : Component
{
    /// <summary>
    /// How far the sprite leans at the middle of a step, in degrees.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Tilt = 9f;

    /// <summary>
    /// Upward offset reached in the middle of a step.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 Hop = new(0f, 0.11f);

    /// <summary>
    /// Set when the entity is moving and allowed to waddle.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsWaddling;

    /// <summary>
    /// How many worn items currently grant this component. Tracked on the server.
    /// </summary>
    [ViewVariables]
    public int ClothingSources;

    [ViewVariables]
    public Vector2 BaseOffset;

    [ViewVariables]
    public Angle BaseRotation;

    /// <summary>
    /// Whether the client pose is currently applied, so stopping can restore the sprite.
    /// </summary>
    [ViewVariables]
    public bool VisualActive;

    /// <summary>
    /// Distance travelled since the last step, using the same step distances as the footstep sounds.
    /// </summary>
    [ViewVariables]
    public float WalkedDistance;

    /// <summary>
    /// Alternates every step so the lean swaps sides.
    /// </summary>
    [ViewVariables]
    public int StepSign = 1;

    [ViewVariables]
    public Vector2 LastPosition;

    [ViewVariables]
    public bool HasLastPosition;
}
