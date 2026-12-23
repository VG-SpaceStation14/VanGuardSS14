using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Actions.Components;

/// <summary>
/// Lets the player controlling this entity use actions.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(SharedActionsSystem))]
public sealed partial class ActionsComponent : Component
{
    /// <summary>
    /// List of actions currently granted to this entity. Iteration order is the insertion (grant) order, which
    /// guarantees stable display ordering between server and client.
    /// On the client, this may contain a mixture of client-side and networked entities.
    /// </summary>
    [DataField]
    // VG-Tweak Start: use an ordered list instead of a HashSet so the order in which actions
    // were granted is preserved when the state is replicated. A HashSet has unstable iteration
    // order, which made the hotbar shuffle every time the server's Actions set re-hashed.
    public List<EntityUid> Actions = new();
    // VG-Tweak End
}

[Serializable, NetSerializable]
public sealed class ActionsComponentState : ComponentState
{
    // VG-Tweak Start: keep the same replicated shape, but use a list so the order in which
    // actions were granted on the server is preserved end-to-end.
    public readonly List<NetEntity> Actions;

    public ActionsComponentState(List<NetEntity> actions)
    {
        Actions = actions;
    }
    // VG-Tweak End
}

/// <summary>
///     Determines how the action icon appears in the hotbar for item actions.
/// </summary>
public enum ItemActionIconStyle : byte
{
    /// <summary>
    /// The default - The item icon will be big with a small action icon in the corner
    /// </summary>
    BigItem,

    /// <summary>
    /// The action icon will be big with a small item icon in the corner
    /// </summary>
    BigAction,

    /// <summary>
    /// BigAction but no item icon will be shown in the corner.
    /// </summary>
    NoItem
}
