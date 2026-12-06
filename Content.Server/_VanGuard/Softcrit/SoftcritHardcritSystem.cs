using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Softcrit;
using Content.Shared.ActionBlocker;
using Content.Shared.Body;
using Content.Shared.Eye.Blinking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Softcrit;

/// <summary>
///     Splits <see cref="MobState.Critical"/> into a conscious softcrit phase and an unconscious hardcrit phase.
/// </summary>
/// <remarks>
///     Softcrit lasts for <see cref="VGCCVars.MobStateSoftcritHardcritDelay"/> seconds. During that time the mob
///     stays knocked down, crawls slower than usual and can whisper. When the timer expires the mob becomes hardcrit:
///     it stays down, cannot move, cannot speak and its eyes are closed until it recovers or dies.
/// </remarks>
public sealed partial class SoftcritHardcritSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private EyeBlinkingSystem _eyeBlinking = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<SoftcritComponent, ComponentShutdown>(OnSoftcritShutdown);
        SubscribeLocalEvent<SoftcritComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        List<EntityUid>? toRemove = null;
        List<(EntityUid Uid, SoftcritComponent Softcrit)>? toHardcrit = null;
        List<(EntityUid Uid, SoftcritComponent Softcrit)>? toKnockDown = null;
        var query = EntityQueryEnumerator<SoftcritComponent, MobStateComponent>();

        while (query.MoveNext(out var uid, out var softcrit, out var mob))
        {
            if (mob.CurrentState != MobState.Critical)
            {
                (toRemove ??= new()).Add(uid);
                continue;
            }

            if (!softcrit.Hardcrit && _timing.CurTime >= softcrit.HardcritAt)
                (toHardcrit ??= new()).Add((uid, softcrit));

            if (!TryComp<KnockedDownComponent>(uid, out var knocked))
                (toKnockDown ??= new()).Add((uid, softcrit));
            else if (knocked.AutoStand)
                _stun.SetAutoStand((uid, knocked), false);
        }

        if (toHardcrit != null)
        {
            foreach (var (uid, softcrit) in toHardcrit)
                EnterHardcrit(uid, softcrit);
        }

        if (toKnockDown != null)
        {
            foreach (var (uid, softcrit) in toKnockDown)
                KnockDown(uid, softcrit);
        }

        if (toRemove == null)
            return;

        foreach (var uid in toRemove)
        {
            if (HasComp<SoftcritComponent>(uid))
                RemComp<SoftcritComponent>(uid);
        }
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        switch (args.NewMobState)
        {
            case MobState.Critical:
                StartSoftcrit(args.Target);
                break;

            case MobState.Alive:
            case MobState.Dead:
                if (HasComp<SoftcritComponent>(args.Target))
                    RemComp<SoftcritComponent>(args.Target);
                break;
        }
    }

    private void StartSoftcrit(EntityUid uid)
    {
        if (HasComp<SoftcritComponent>(uid))
            return;

        var softcrit = AddComp<SoftcritComponent>(uid);
        var delay = Math.Max(0f, _cfg.GetCVar(VGCCVars.MobStateSoftcritHardcritDelay));
        softcrit.HardcritAt = _timing.CurTime + TimeSpan.FromSeconds(delay);

        if (TryComp<KnockedDownComponent>(uid, out var knocked))
            softcrit.PreviousAutoStand = knocked.AutoStand;

        KnockDown(uid, softcrit);
        _movementSpeed.RefreshMovementSpeedModifiers(uid);
        _blocker.UpdateCanMove(uid);
    }

    private void EnterHardcrit(EntityUid uid, SoftcritComponent softcrit)
    {
        softcrit.Hardcrit = true;
        Dirty(uid, softcrit);

        CloseEyes(uid, softcrit);
        _blocker.UpdateCanMove(uid);
    }

    private void KnockDown(EntityUid uid, SoftcritComponent softcrit)
    {
        if (!TryComp<KnockedDownComponent>(uid, out var knocked))
        {
            knocked = AddComp<KnockedDownComponent>(uid);
            softcrit.AddedKnockdown = true;
        }

        _stun.SetAutoStand((uid, knocked), false);
    }

    private void OnSoftcritShutdown(Entity<SoftcritComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        var uid = ent.Owner;

        OpenEyes(ent.Comp);

        if (ent.Comp.AddedKnockdown)
        {
            RemComp<KnockedDownComponent>(uid);
        }
        else if (TryComp<KnockedDownComponent>(uid, out var knocked))
        {
            _stun.SetAutoStand((uid, knocked), ent.Comp.PreviousAutoStand);
        }

        _movementSpeed.RefreshMovementSpeedModifiers(uid);
        _blocker.UpdateCanMove(uid);
    }

    private void OnRefreshSpeed(Entity<SoftcritComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Hardcrit || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.ModifySpeed(Math.Max(0f, _cfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier)));
    }

    private void CloseEyes(EntityUid uid, SoftcritComponent softcrit)
    {
        if (softcrit.ClosedEyes.Count != 0)
            return;

        CloseEye(uid, softcrit);

        if (!TryComp<BodyComponent>(uid, out var body))
            return;

        foreach (var organ in body.Organs?.ContainedEntities ?? [])
            CloseEye(organ, softcrit);
    }

    private void CloseEye(EntityUid uid, SoftcritComponent softcrit)
    {
        if (!TryComp<EyeBlinkingComponent>(uid, out var eyes)
            || (eyes.Status & BlinkStatus.EyesClosed) != BlinkStatus.Normal)
        {
            return;
        }

        _eyeBlinking.SetEyesClosed(uid, true);
        softcrit.ClosedEyes.Add(uid);
    }

    private void OpenEyes(SoftcritComponent softcrit)
    {
        foreach (var uid in softcrit.ClosedEyes)
        {
            if (!TerminatingOrDeleted(uid) && HasComp<EyeBlinkingComponent>(uid))
                _eyeBlinking.SetEyesClosed(uid, false);
        }

        softcrit.ClosedEyes.Clear();
    }
}
