using Content.Shared.ActionBlocker;
using Content.Shared.Eye.Blinking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Stunnable;
using Content.Shared._VanGuard.CCVars;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._VanGuard.Softcrit;

/// <summary>
///     Drives the softcrit → hardcrit phase split inside
///     <see cref="MobState.Critical"/>.
///
///     Softcrit is the conscious, crawling phase: the mob lays down, drops
///     the action blocker for movement so the existing crawl pipeline
///     (<see cref="KnockedDownComponent"/> + <see cref="CrawlerComponent"/>)
///     becomes the only way to move, and applies an extra slowdown via the
///     <see cref="KnockedDownRefreshEvent"/> chain so softcrit crawling is
///     noticeably slower than ordinary crawling.
///
///     Hardcrit is the unconscious phase: in addition to everything upstream
///     <see cref="MobStateSystem"/> already blocks, this system adds
///     <see cref="HardcritComponent"/> which subscribes to
///     <see cref="UpdateCanMoveEvent"/> to deny movement completely. Speech,
///     attacks, item usage, equipping and similar actions are already denied
///     by upstream's <see cref="MobStateSystem"/> while in
///     <see cref="MobState.Critical"/>; we only need to re-assert the
///     movement block here.
///
///     The transition from softcrit to hardcrit happens
///     <see cref="VGCCVars.MobStateSoftcritHardcritDelay"/> seconds after the
///     mob first entered <see cref="MobState.Critical"/>. A delay of 0
///     (the default) means the mob enters hardcrit immediately on crit,
///     matching the legacy single-phase behaviour.
/// </summary>
public abstract partial class SharedSoftcritHardcritSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private EyeBlinkingSystem _eyeBlinking = default!;
    [Dependency] private EntityQuery<SoftcritComponent> _softcritQuery = default!;
    [Dependency] private EntityQuery<HardcritComponent> _hardcritQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        // SoftcritComponent has [AutoGenerateComponentState], so the Robust
        // source generator emits a `SoftcritComponent_AutoNetworkSystem` that
        // already subscribes to ComponentGetState for us. Registering a manual
        // handler here would collide with that auto-generated subscription
        // ("Duplicate Subscriptions" thrown from EntityEventBus.Directed).
        // HardcritComponent has no [AutoGenerateComponentState] (it carries
        // no stateful fields) so there is no auto-generated handler for it,
        // and we keep our manual subscription below.
        SubscribeLocalEvent<HardcritComponent, ComponentGetState>(OnHardcritGetState);
        SubscribeLocalEvent<SoftcritComponent, ComponentInit>(OnSoftcritInit);
        SubscribeLocalEvent<HardcritComponent, ComponentInit>(OnHardcritInit);
        SubscribeLocalEvent<HardcritComponent, ComponentShutdown>(OnHardcritShutdown);

        // Movement denial for hardcrit. Softcrit intentionally does NOT
        // subscribe here so the existing crawl pipeline can drive movement.
        SubscribeLocalEvent<HardcritComponent, UpdateCanMoveEvent>(OnHardcritCanMove);

        // Extra softcrit crawl slowdown, applied after the upstream Crawler
        // modifier so crawling becomes noticeably slower than usual.
        SubscribeLocalEvent<SoftcritComponent, KnockedDownRefreshEvent>(OnSoftcritSpeedModifier,
            after: new[] { typeof(SharedStunSystem) });

        // MobStateChangedEvent is raised by MobStateSystem.StateMachine.
        // SharedStunSystem subscribes to the directed flavour
        // (<MobStateComponent, MobStateChangedEvent>), so we cannot also
        // subscribe to that pair: EntityEventBus throws "Duplicate
        // Subscriptions". Use the broadcast flavour
        // (<MobStateChangedEvent>) instead, which is what XATDeathSystem
        // and RespawnRuleSystem already do. Broadcast and directed are
        // different subscription tables and do not collide.
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChangedBroadcast);

        // Whisper gating. The upstream MobStateSystem.OnSpeakAttempt
        // cancels SpeakAttemptEvent for the whole MobState.Critical state,
        // which would also block whispers. We expose a separate
        // WhisperAttemptEvent so ChatSystem.SendEntityWhisper can ask
        // again: softcrit is allowed to whisper, hardcrit is not.
        SubscribeLocalEvent<SoftcritComponent, WhisperAttemptEvent>(OnSoftcritWhisperAttempt);
        SubscribeLocalEvent<HardcritComponent, WhisperAttemptEvent>(OnHardcritWhisperAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Walk every softcrit and promote the ones whose timer has elapsed
        // to the unconscious hardcrit phase.
        var query = EntityQueryEnumerator<SoftcritComponent>();
        while (query.MoveNext(out var uid, out var soft))
        {
            if (!soft.Applied)
            {
                // Apply() ran as part of OnMobStateChanged; if a freshly-
                // networked component lands without our entry handler having
                // fired yet, finish the setup here.
                ApplySoftcritEffects(uid, soft);
            }

            // HardcritAt == TimeSpan.MinValue means the mob should promote
            // immediately (delay was set to 0 at EnsureSoftcrit time).
            // Otherwise wait until the timer elapses.
            if (soft.HardcritAt != TimeSpan.MinValue && _timing.CurTime < soft.HardcritAt)
                continue;

            // Promote to hardcrit. RemComp is deferred to avoid tearing
            // SoftcritComponent out from under the enumerator.
            RemCompDeferred<SoftcritComponent>(uid);
            EnsureComp<HardcritComponent>(uid);
        }
    }

    // Broadcast handler. MobStateSystem raises MobStateChangedEvent through
    // both broadcast (RaiseLocalEvent(ref ev)) and directed (ComponentEvent
    // machinery) channels; we only need the broadcast side here because the
    // directed pair (MobStateComponent, MobStateChangedEvent) is already
    // taken by SharedStunSystem.
    private void OnMobStateChangedBroadcast(MobStateChangedEvent args)
    {
        switch (args.NewMobState)
        {
            case MobState.Critical:
                EnsureSoftcrit(args.Target);
                break;

            case MobState.Alive:
                ClearPhases(args.Target, MobState.Alive);
                break;

            case MobState.Dead:
                ClearPhases(args.Target, MobState.Dead);
                break;

            case MobState.Invalid:
            default:
                break;
        }
    }

    private void OnSoftcritInit(Entity<SoftcritComponent> ent, ref ComponentInit args)
    {
        ApplySoftcritEffects(ent.Owner, ent.Comp);
    }

    private void OnHardcritInit(Entity<HardcritComponent> ent, ref ComponentInit args)
    {
        // Hardcrit is a strict superset of softcrit's effects: drop the
        // softcrit phase so we no longer try to keep the crawling pipeline
        // alive. Use immediate RemComp here (rather than the deferred one
        // used elsewhere) so the UpdateCanMove re-evaluation below sees a
        // consistent component set: with SoftcritComponent still present,
        // the MobStateSystem.OnUpdateCanMoveAttempt would not cancel
        // UpdateCanMoveEvent because SoftcritComponent would mask the
        // Critical state. HardcritComponent.OnHardcritCanMove still cancels
        // the event, but doing the immediate removal here keeps the contract
        // visible to every other subscriber that runs after this one.
        RemComp<SoftcritComponent>(ent.Owner);

        // StandingState is already down from the upstream
        // OnStateEnteredSubscribers call when the mob first entered Critical.

        // Hardcrit re-asserts the movement block now that the upstream
        // MobStateSystem blocker has been bypassed for the softcrit window.
        _blocker.UpdateCanMove(ent.Owner);

        // An unconscious hardcrit mob should have its eyes closed. The
        // upstream EyeBlinkingSystem.OnMobStateChanged only flips the
        // Dead flag for the MobState.Dead transition; we drive the
        // EyesClosed flag here. We remember whether the mob already had
        // its eyes closed via the toggle action so we don't fight the
        // player's choice on recovery.
        if (TryComp<EyeBlinkingComponent>(ent.Owner, out var eyes)
            && (eyes.Status & BlinkStatus.EyesClosed) == BlinkStatus.Normal)
        {
            _eyeBlinking.SetEyesClosed(ent.Owner, true);
            ent.Comp.ClosedEyesOnEntry = true;
        }
    }

    private void OnHardcritShutdown(Entity<HardcritComponent> ent, ref ComponentShutdown args)
    {
        // Restore normal movement evaluation when the mob leaves hardcrit
        // (recovery to Alive or transition to Dead handled by the caller).
        _blocker.UpdateCanMove(ent.Owner);

        // Reopen the eyes only if we closed them ourselves on entry. If
        // the player closed them voluntarily before entering hardcrit,
        // their ClosedEyesOnEntry would be false (the EyesClosed flag was
        // already set) and we leave the choice alone. For the Dead
        // transition the eye flag is also reset by EyeBlinkingSystem.
        if (ent.Comp.ClosedEyesOnEntry)
            _eyeBlinking.SetEyesClosed(ent.Owner, false);
    }

    private void OnHardcritCanMove(Entity<HardcritComponent> ent, ref UpdateCanMoveEvent args)
    {
        // Block movement while the mob is still in MobState.Critical
        // (real hardcrit) or MobState.Dead (corpse). Do not block during
        // the Critical → Alive transition frame, where
        // MobStateSystem.OnStateEnteredSubscribers calls UpdateCanMove
        // BEFORE our MobStateChangedEvent broadcast handler gets to
        // remove HardcritComponent via RemCompDeferred. Without this
        // check the gate would also fire on the recovery frame and the
        // freshly healed mob would not be able to walk until the next
        // tick even though every other recovery path was correct.
        if (!TryComp<MobStateComponent>(ent, out var mob) || mob.CurrentState != MobState.Alive)
            args.Cancel();
    }

    private void OnSoftcritSpeedModifier(Entity<SoftcritComponent> ent, ref KnockedDownRefreshEvent args)
    {
        // CrawlerComponent handler already multiplied CrawlerComponent.SpeedModifier
        // into args.SpeedModifier; we apply the softcrit penalty on top so
        // softcrit crawling is intentionally slower than normal crawling.
        var mult = Math.Max(0f, _cfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier));
        args.SpeedModifier *= mult;
    }

    // Softcrit mobs are conscious. They cannot speak normally because
    // upstream MobStateSystem.OnSpeakAttempt cancels SpeakAttemptEvent for
    // the entire Critical state, but a conscious wounded character can
    // plausibly still whisper, so the WhisperAttemptEvent passes by
    // default and we leave it un-cancelled.
    private void OnSoftcritWhisperAttempt(Entity<SoftcritComponent> ent, ref WhisperAttemptEvent args)
    {
        // Intentionally empty: the event defaults to "not cancelled".
    }

    // Hardcrit mobs are unconscious. The upstream SpeakAttemptEvent gate
    // would already block normal speech; we re-cancel WhisperAttemptEvent
    // here so ChatSystem.SendEntityWhisper cannot bypass the gate through
    // its ignoreActionBlocker flag.
    private void OnHardcritWhisperAttempt(Entity<HardcritComponent> ent, ref WhisperAttemptEvent args)
    {
        args.Cancel();
    }

    // SoftcritComponent handles its own state through the source-generator
    // emitted SoftcritComponent_AutoNetworkSystem (see [AutoGenerateComponentState]
    // on the component); we used to own a manual handler here, but it collided
    // with that auto-generated subscription on EntitySystemManager.Initialize.
    // HardcritComponent has no [AutoGenerateComponentState] because it carries
    // no stateful fields, so we still subscribe manually below.
    private void OnHardcritGetState(Entity<HardcritComponent> ent, ref ComponentGetState args)
    {
        // HardcritComponent carries no stateful data; an empty state class
        // keeps the networker happy and lets the client remove the component
        // when the server drops it.
        args.State = new HardcritComponentState();
    }

    private void EnsureSoftcrit(EntityUid uid)
    {
        // Both phases are mutually exclusive: clear hardcrit first so the
        // mob is in a known clean state before the softcrit phase starts.
        RemCompDeferred<HardcritComponent>(uid);

        if (_softcritQuery.HasComponent(uid))
            return;

        var comp = EnsureComp<SoftcritComponent>(uid);
        var delay = Math.Max(0f, _cfg.GetCVar(VGCCVars.MobStateSoftcritHardcritDelay));
        comp.HardcritAt = delay > 0f
            ? _timing.CurTime + TimeSpan.FromSeconds(delay)
            : TimeSpan.MinValue;
        Dirty(uid, comp);

        // ApplySoftcritEffects will be invoked from OnSoftcritInit/Update
        // once the component is initialised; calling it here would race the
        // ComponentInit handler.
    }

    private void ApplySoftcritEffects(EntityUid uid, SoftcritComponent soft)
    {
        if (soft.Applied)
            return;

        // Add CrawlerComponent BEFORE KnockedDownComponent: when the latter's
        // ComponentInit handler fires RefreshKnockedMovement and raises
        // KnockedDownRefreshEvent, the CrawlerComponent handler must already
        // be present so the base crawl speed multiplier (0.4) is included in
        // the modifier. Adding them in the opposite order would skip the
        // crawler modifier on the first refresh, producing a noticeably
        // faster softcrit-crawl on the entry frame than on subsequent
        // frames.
        EnsureComp<CrawlerComponent>(uid);
        EnsureComp<KnockedDownComponent>(uid, out var knocked);

        soft.Applied = true;
        Dirty(uid, soft);

        // Disable automatic standing. The mob may have already been
        // knocked down before entering softcrit (e.g. from a slip), and
        // SharedStunSystem.Update() will call TryStanding on any
        // KnockedDownComponent whose NextUpdate timer has elapsed. Without
        // this, the mob would pop back to its feet mid-softcrit, breaking
        // the "lying down" expectation.
        _stun.SetAutoStand((uid, knocked), false);

        // Force the move blocker to re-evaluate; the upstream state change
        // had it locked, but softcrit wants the player to be able to crawl.
        _blocker.UpdateCanMove(uid);
    }

    private void ClearPhases(EntityUid uid, MobState newState)
    {
        // RemCompDeferred so we don't tear the phase tracker components
        // out from under handlers that may still be reading them on this
        // tick.
        RemCompDeferred<SoftcritComponent>(uid);
        RemCompDeferred<HardcritComponent>(uid);

        // Crawl pipeline cleanup is only relevant for recovery back to Alive.
        // For the Dead transition we leave both KnockedDownComponent and
        // CrawlerComponent in place so the corpse stays lying down:
        //   - SharedStunSystem.OnCrawlerShutdown unconditionally calls
        //     ForceStandUp, which would stand the corpse up.
        //   - Removing KnockedDownComponent triggers OnKnockShutdown →
        //     StandingStateSystem.Stand, which would also stand the corpse.
        // Both component removals happen naturally during entity teardown.
        if (newState != MobState.Alive)
            return;

        // The upstream MobStateSystem.OnStateExitSubscribers calls
        // _standing.Stand when leaving Critical, but the KnockedDownComponent
        // handler cancels that StandAttemptEvent. Drop the KnockedDownComponent
        // first so its ComponentShutdown handler calls _standingState.Stand
        // in this same stack frame.
        RemComp<KnockedDownComponent>(uid);

        // CrawlerComponent has no visual or movement effect on its own; we
        // just need it gone so the shared stun system stops reapplying the
        // crawl modifier on the next RefreshMovementSpeedModifiersEvent.
        // KnockedDownComponent was already removed above so OnCrawlerShutdown
        // short-circuits via the `Resolve` check in ForceStandUp.
        RemComp<CrawlerComponent>(uid);
    }

    /// <summary>
    ///     Returns true if the entity is currently in the softcrit phase.
    /// </summary>
    public bool IsInSoftcrit(EntityUid uid)
    {
        return _softcritQuery.HasComponent(uid);
    }

    /// <summary>
    ///     Returns true if the entity is currently in the hardcrit phase.
    /// </summary>
    public bool IsInHardcrit(EntityUid uid)
    {
        return _hardcritQuery.HasComponent(uid);
    }

    /// <summary>
    ///     Semantic consciousness check that does not collide with upstream
    ///     <see cref="MobStateSystem.CheckConcious"/>. Softcrit is conscious,
    ///     hardcrit is unconscious. Mobs that are not in any soft/hard
    ///     phase (Alive, Dead) inherit the upstream behaviour: Alive is
    ///     conscious, Dead is unconscious.
    ///
    ///     This API intentionally diverges from
    ///     <see cref="ActionBlockerSystem.CanConsciouslyPerformAction"/>:
    ///     that upstream API cancels conscious actions for the entire
    ///     <see cref="MobState.Critical"/> state, which is required by
    ///     the existing Vehicle, Action, Inventory and Interaction
    ///     systems that legitimately need to deny heavy interaction to a
    ///     downed mob. Consumers that want to know "is the mob awake"
    ///     should use this method instead.
    /// </summary>
    public bool IsConscious(EntityUid uid)
    {
        if (_softcritQuery.HasComponent(uid))
            return true;
        if (_hardcritQuery.HasComponent(uid))
            return false;
        // No soft/hard phase: delegate to the upstream MobState.
        if (!TryComp<MobStateComponent>(uid, out var mob))
            return true;
        return mob.CurrentState == MobState.Alive;
    }

    /// <summary>
    ///     Forces the softcrit → hardcrit transition to fire on the next
    ///     <see cref="Update"/> tick by setting
    ///     <see cref="SoftcritComponent.HardcritAt"/> to the current game time.
    ///     Returns false if the entity is not currently in the softcrit phase.
    /// </summary>
    public bool ForceHardcritTick(EntityUid uid)
    {
        if (!_softcritQuery.TryComp(uid, out var soft))
            return false;

        soft.HardcritAt = _timing.CurTime;
        Dirty(uid, soft);
        return true;
    }
}

[Serializable, NetSerializable]
public sealed class HardcritComponentState : ComponentState
{
}
