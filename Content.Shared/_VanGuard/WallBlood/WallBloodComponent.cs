using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.WallBlood;

/// <summary>
/// A splash of blood left on a wall. The entity is parented to the wall, so it disappears with it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WallBloodComponent : Component
{
    /// <summary>
    /// Colour of the blood, taken from whoever left the splash.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.Red;

    /// <summary>
    /// How much blood went into this splash, used when more splashes are added to the same wall.
    /// </summary>
    [DataField]
    public float Amount = 0.2f;

    /// <summary>
    /// When the splash was left, used to retire the oldest one on a crowded wall.
    /// </summary>
    [DataField]
    public TimeSpan CreatedAt;
}
