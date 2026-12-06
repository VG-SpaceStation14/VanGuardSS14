using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Softcrit;

/// <summary>
///     Tracks a mob's phase while it is in <see cref="Mobs.MobState.Critical"/>.
/// </summary>
/// <remarks>
///     The component is added when the mob enters critical and removed when it recovers or dies. While
///     <see cref="Hardcrit"/> is false the mob is conscious and may crawl; once the timer expires the flag is set and
///     the mob becomes an unconscious, immobile hardcrit mob.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SoftcritComponent : Component
{
    /// <summary>
    ///     Whether the mob has progressed from softcrit to hardcrit.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Hardcrit;

    /// <summary>
    ///     Game time at which the mob stops being conscious and enters hardcrit.
    /// </summary>
    [DataField]
    public TimeSpan HardcritAt;

    /// <summary>
    ///     Whether the knocked-down state was added by this system and therefore has to be removed on recovery.
    /// </summary>
    [DataField]
    public bool AddedKnockdown;

    /// <summary>
    ///     Auto-stand value of a pre-existing knockdown, restored when the critical phase ends.
    /// </summary>
    [DataField]
    public bool PreviousAutoStand;

    /// <summary>
    ///     Eyes closed by this system on entering hardcrit, so they can be opened again on recovery.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> ClosedEyes = new();
}
