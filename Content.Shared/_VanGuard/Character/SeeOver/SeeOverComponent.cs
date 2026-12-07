using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Character.SeeOver;

/// <summary>
/// Marks a mob as able to see over obstacles that opt into one or more named groups.
/// The draw depth override is applied locally by the client.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SeeOverComponent : Component
{
    /// <summary>
    /// Groups whose obstacles should be drawn below this mob.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public List<string> Groups = new();
}
