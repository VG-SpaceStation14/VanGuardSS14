using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.CharacterHeadshot;

/// <summary>
/// Networked marker that tells clients this entity has a validated headshot snapshot.
/// The actual image bytes stay on the server and are served on request.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CharacterHeadshotComponent : Component
{
}
