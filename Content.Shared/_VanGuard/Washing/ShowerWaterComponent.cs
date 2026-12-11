namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// Marks the separate water entity attached to a shower. The fixture draws below mobs, while this
/// entity draws above them so only the water appears in front of the player.
/// </summary>
[RegisterComponent]
public sealed partial class ShowerWaterComponent : Component
{
}
