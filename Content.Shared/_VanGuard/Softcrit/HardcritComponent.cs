using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Softcrit;

/// <summary>
///     Marks an entity as being in the hardcrit (unconscious, immobile) phase of
///     <see cref="Content.Shared.Mobs.MobState.Critical"/>.
///
///     Combined with the upstream <see cref="Content.Shared.Mobs.Systems.MobStateSystem"/>
///     blockers it denies conscious actions, movement (via
///     <see cref="Content.Shared.Movement.Events.UpdateCanMoveEvent"/>) and speech,
///     while leaving the lying-down sprite / collision mask that was already
///     applied when the mob entered the critical state untouched.
///
///     The component itself carries no stateful fields; its mere presence
///     drives the gating logic, so <see cref="NetworkedComponent"/> alone is
///     enough to propagate add/remove to clients.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedSoftcritHardcritSystem))]
public sealed partial class HardcritComponent : Component
{
    /// <summary>
    ///     Tracks whether the eyes-closed flag was set by the softcrit /
    ///     hardcrit system on entry. Used so that recovery back to Alive
    ///     only opens the eyes if the softcrit / hardcrit system actually
    ///     closed them; if the player closed their own eyes via the eye
    ///     toggle action before entering hardcrit, we leave their choice
    ///     alone on recovery.
    /// </summary>
    [DataField]
    public bool ClosedEyesOnEntry;
}
