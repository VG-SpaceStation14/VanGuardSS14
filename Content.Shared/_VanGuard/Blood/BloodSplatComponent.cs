using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Blood;

/// <summary>
/// A splash of blood on a wall or on the floor. The entity is parented to whatever it was left on,
/// so it disappears together with that wall or grid.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class BloodSplatComponent : Component
{
    /// <summary>
    /// Colour of the blood, taken from whoever bled here.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.Red;

    /// <summary>
    /// How much blood went into this splash.
    /// </summary>
    [DataField]
    public float Amount = 0.2f;

    /// <summary>
    /// When the splash was left, used to retire the oldest one on a crowded tile.
    /// </summary>
    [DataField]
    public TimeSpan CreatedAt;
}
