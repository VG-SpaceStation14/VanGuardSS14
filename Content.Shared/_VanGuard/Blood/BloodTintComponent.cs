using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Blood;

/// <summary>
/// Tints any blood visual (splash or impact animation) with the colour of the blood it came from.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class BloodTintComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.Red;
}
