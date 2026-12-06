using Content.Shared.Actions.Events;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs;
using Content.Shared.Damage.ForceSay;
using Content.Shared.Damage.Systems;
using Content.Shared.Emoting;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Pointing;
using Content.Shared.Pulling.Events;
using Content.Shared.Speech;
using Content.Shared.Standing;
using Content.Shared.Strip.Components;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using System.Linq;
using Content.Shared.Popups;
// VG-Tweak Start: VanGuard softcrit / hardcrit phase split.
using Content.Shared._VanGuard.Softcrit;
// VG-Tweak End

namespace Content.Shared.Mobs.Systems;

public partial class MobStateSystem
{
    //General purpose event subscriptions. If you can avoid it register these events inside their own systems
    private void SubscribeEvents()
    {
        SubscribeLocalEvent<MobStateComponent, ChangeDirectionAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, UseAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, AttackAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, ThrowAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, EmoteAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, DropAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, PickupAttemptEvent>(CheckAct);
        // VG-Tweak Start: dead/critical mobs can still be pulled as corpses.
        SubscribeLocalEvent<MobStateComponent, StartPullAttemptEvent>(OnStartPullAttempt);
        // VG-Tweak End
        // VG-Tweak Start: softcrit mobs may crawl while in critical state.
        SubscribeLocalEvent<MobStateComponent, UpdateCanMoveEvent>(OnUpdateCanMoveAttempt);
        // VG-Tweak End
        SubscribeLocalEvent<MobStateComponent, StandAttemptEvent>(CheckAct);
        SubscribeLocalEvent<MobStateComponent, PointAttemptEvent>(OnPointAttempt);
    }

    // VG-Tweak Start: only a dead/critical puller is blocked, not a dead target.
    private void OnStartPullAttempt(Entity<MobStateComponent> ent, ref StartPullAttemptEvent args)
    {
        if (args.Puller == ent.Owner)
            CheckAct(ent.Owner, ent.Comp, args);
    }
    // VG-Tweak End

    [SubscribeLocalEvent]
    private void OnUnbuckleAttempt(Entity<MobStateComponent> ent, ref UnbuckleAttemptEvent args)
    {
        // TODO is this necessary?
        // Shouldn't the interaction have already been blocked by a general interaction check?
        if (args.User == ent.Owner && IsIncapacitated(ent))
            args.Cancelled = true;
    }

    private void Down(EntityUid target)
    {
        _standing.Down(target);
        var ev = new DropHandItemsEvent();
        RaiseLocalEvent(target, ref ev);
    }

    [SubscribeLocalEvent]
    private void CheckConcious(Entity<MobStateComponent> ent, ref ConsciousAttemptEvent args)
    {
        switch (ent.Comp.CurrentState)
        {
            case MobState.Dead:
            case MobState.Critical:
                args.Cancelled = true;
                break;
        }
    }

    private void OnStateExitSubscribers(EntityUid target, MobStateComponent component, MobState state)
    {
        switch (state)
        {
            case MobState.Alive:
                //unused
                break;
            case MobState.Critical:
                _standing.Stand(target);
                break;
            case MobState.Dead:
                RemComp<CollisionWakeComponent>(target);
                _standing.Stand(target);
                break;
            case MobState.Invalid:
                //unused
                break;
            default:
                throw new NotImplementedException();
        }
    }

    private void OnStateEnteredSubscribers(EntityUid target, MobStateComponent component, MobState state)
    {
        // All of the state changes here should already be networked, so we do nothing if we are currently applying a
        // server state.
        if (_timing.ApplyingState)
            return;

        _blocker.UpdateCanMove(target); //update movement anytime a state changes
        switch (state)
        {
            case MobState.Alive:
            {
                _standing.Stand(target);
                _appearance.SetData(target, MobStateVisuals.State, MobState.Alive);
                break;
            }
            case MobState.Critical:
            {
                Down(target);
                _appearance.SetData(target, MobStateVisuals.State, MobState.Critical);
                break;
            }
            case MobState.Dead:
            {
                EnsureComp<CollisionWakeComponent>(target);
                Down(target);
                _appearance.SetData(target, MobStateVisuals.State, MobState.Dead);
                break;
            }
            case MobState.Invalid:
            {
                //unused;
                break;
            }
            default:
            {
                throw new NotImplementedException();
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnAttemptToolRefine(Entity<MobStateComponent> ent, ref AttemptToolRefineEvent args)
    {
        if (!IsDead(ent, ent))
        {
            args = args with { IsCancelled = true, BlockCause = Loc.GetString("refined-slice-verb-target-isnt-dead") };
        }
    }

    #region Event Subscribers

    [SubscribeLocalEvent]
    private void OnSleepAttempt(EntityUid target, MobStateComponent component, ref TryingToSleepEvent args)
    {
        if (IsDead(target, component))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnGettingStripped(EntityUid target, MobStateComponent component, BeforeGettingStrippedEvent args)
    {
        // Incapacitated or dead targets get stripped two or three times as fast. Makes stripping corpses less tedious.
        if (IsDead(target, component))
            args.Multiplier /= 3;
        else if (IsCritical(target, component))
            args.Multiplier /= 2;
    }

    [SubscribeLocalEvent]
    private void OnSpeakAttempt(EntityUid uid, MobStateComponent component, SpeakAttemptEvent args)
    {
        if (HasComp<AllowNextCritSpeechComponent>(uid))
        {
            RemCompDeferred<AllowNextCritSpeechComponent>(uid);
            return;
        }

        // VG-Tweak Start: conscious softcrit mobs can whisper.
        if (component.CurrentState == MobState.Critical
            && TryComp<SoftcritComponent>(uid, out var softcrit)
            && !softcrit.Hardcrit
            && softcrit.LifeStage <= ComponentLifeStage.Running)
        {
            return;
        }
        // VG-Tweak End

        CheckAct(uid, component, args);
    }

    private void CheckAct(EntityUid target, MobStateComponent component, CancellableEntityEventArgs args)
    {
        switch (component.CurrentState)
        {
            case MobState.Dead:
            case MobState.Critical:
                args.Cancel();
                break;
        }
    }

    // VG-Tweak Start: softcrit mobs may crawl, hardcrit mobs may not.
    private void OnUpdateCanMoveAttempt(EntityUid uid, MobStateComponent component, UpdateCanMoveEvent args)
    {
        if (component.CurrentState == MobState.Dead
            || (component.CurrentState == MobState.Critical
                && (!TryComp<SoftcritComponent>(uid, out var softcrit)
                    || softcrit.Hardcrit
                    || softcrit.LifeStage > ComponentLifeStage.Running)))
        {
            args.Cancel();
        }
    }
    // VG-Tweak End

    private void OnPointAttempt(Entity<MobStateComponent> ent, ref PointAttemptEvent args)
    {
        switch (ent.Comp.CurrentState)
        {
            case MobState.Dead:
            case MobState.Critical:
                args.Cancel();
                break;
        }
    }

    [SubscribeLocalEvent]

    private void OnEquipAttempt(EntityUid target, MobStateComponent component, IsEquippingAttemptEvent args)
    {
        // is this a self-equip, or are they being stripped?
        if (args.User == target)
            CheckAct(target, component, args);
    }

    [SubscribeLocalEvent]
    private void OnUnequipAttempt(EntityUid target, MobStateComponent component, IsUnequippingAttemptEvent args)
    {
        // is this a self-equip, or are they being stripped?
        if (args.User == target)
            CheckAct(target, component, args);
    }

    [SubscribeLocalEvent]
    private void OnCombatModeShouldHandInteract(EntityUid uid, MobStateComponent component, ref CombatModeShouldHandInteractEvent args)
    {
        // Disallow empty-hand-interacting in combat mode
        // for non-dead mobs
        if (!IsDead(uid, component))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnAttemptPacifiedAttack(Entity<MobStateComponent> ent, ref AttemptPacifiedAttackEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnDamageModify(Entity<MobStateComponent> ent, ref DamageModifyEvent args)
    {
        args.Damage *= _damageable.UniversalMobDamageModifier;
    }

    [SubscribeLocalEvent]
    private void OnIncapCuffCheck(Entity<MobStateComponent> ent, ref CheckIncapacitatedCuffEvent args)
    {
        if (IsIncapacitated(ent, ent.Comp))
            args.Incapacitated = true;
    }

    #endregion
}
