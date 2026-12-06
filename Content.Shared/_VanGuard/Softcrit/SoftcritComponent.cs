using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Softcrit;

/// <summary>
///     Marks an entity as being in the softcrit (conscious but incapacitated)
///     phase of <see cref="Content.Shared.Mobs.MobState.Critical"/>.
///
///     The owning system keeps this component in place until either:
///     <list type="bullet">
///         <item>the hardcrit delay elapses and <see cref="HardcritComponent"/> is added,</item>
///         <item>the mob heals back to <see cref="Content.Shared.Mobs.MobState.Alive"/>.</item>
///     </list>
///
///     While present the mob is forced to lay down and can only move via
///     crawling through the existing <see cref="Stunnable.KnockedDownComponent"/>
///     and <see cref="Stunnable.CrawlerComponent"/> pipeline.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedSoftcritHardcritSystem))]
public sealed partial class SoftcritComponent : Component
{
    /// <summary>
    ///     Game time at which the softcrit phase ends and the mob is expected
    ///     to enter the unconscious hardcrit phase. <see cref="System.DateTime.MinValue"/>
    ///     means no transition is scheduled.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan HardcritAt;

    /// <summary>
    ///     Whether the entry logic has already applied the down/crawl side
    ///     effects (knocked down, crawler, lying down). Acts as a safety net
    ///     to keep <see cref="SharedSoftcritHardcritSystem.OnCritEntered"/>
    ///     idempotent even when the component is somehow present before the
    ///     state-change handler runs.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Applied;
}
