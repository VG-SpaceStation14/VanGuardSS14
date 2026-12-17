using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Access.Components;

/// <summary>
///     Marks an entity as a holder of a single ID card stored in an item slot.
///     Access and identity lookups can resolve the contained card through this component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class IdCardHolderComponent : Component
{
    /// <summary>
    ///     The item slot that contains the ID card.
    /// </summary>
    [DataField(required: true)]
    [AutoNetworkedField]
    public string SlotId = "wallet-id";
}
