
namespace Content.Shared._VanGuard.Animation.Storage;

/// <summary>
/// Replaces the whole-closet scale pulse with a swinging door overlay for full-size closets.
/// The animation is client-side; this component only carries the visual parameters.
/// </summary>
[RegisterComponent]
public sealed partial class ClosetDoorAnimationComponent : Component
{
    /// <summary>
    /// When false the closet keeps the old container pulse and does not get a door overlay.
    /// </summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>
    /// Horizontal hinge position in source pixels, relative to the door sprite center.
    /// </summary>
    [DataField]
    public float HingeX = -6.5f;

    /// <summary>
    /// Maximum opening angle in degrees.
    /// </summary>
    [DataField]
    public float OpenAngle = 140f;

    /// <summary>
    /// How much the door is squashed along Y while it swings.
    /// </summary>
    [DataField]
    public float Squish = 0.2f;

    /// <summary>
    /// Duration of the door swing in seconds.
    /// </summary>
    [DataField]
    public float Duration = 0.2f;

    /// <summary>
    /// Back-side door state used at angles of 90 degrees or more. When null it is derived from
    /// the storage's closed base state (<c>stateBaseClosed + "_back"</c>).
    /// </summary>
    [DataField]
    public string? StateDoorBack;
}
