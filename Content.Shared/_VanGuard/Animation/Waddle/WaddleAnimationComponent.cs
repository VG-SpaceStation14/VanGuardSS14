using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Animation.Waddle;

/// <summary>
/// Makes the entity rock and hop while it walks, with an alternating tilt on every step.
/// The visual part is played entirely on the client.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, true)]
public sealed partial class WaddleAnimationComponent : Component
{
    /// <summary>
    /// Duration of a single step.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StepDuration = TimeSpan.FromSeconds(0.6);

    /// <summary>
    /// How far the sprite leans during a step, in degrees.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Tilt = 18f;

    /// <summary>
    /// Upward offset reached in the middle of a step.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 Hop = new(0f, 0.22f);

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

    /// <summary>
    /// Which way the next step leans. Kept so a restarted animation keeps alternation.
    /// </summary>
    [ViewVariables]
    public bool LastStep;

    [ViewVariables]
    public Vector2 BaseOffset;

    [ViewVariables]
    public Angle BaseRotation;

    /// <summary>
    /// Whether the client animation is currently applied, so stopping it can restore the sprite.
    /// </summary>
    [ViewVariables]
    public bool VisualActive;
}
