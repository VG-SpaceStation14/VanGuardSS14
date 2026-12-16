using System.Linq;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Standing;
using Content.Server._VanGuard.Blood;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Stacks;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Damage.Prototypes;
using Content.Server.Chat.Systems;
using Content.Server.Stack;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Medicine.Surgery;

/// <summary>
///     Server-authoritative surgical operations.
/// </summary>
/// <remarks>
///     A procedure is a list of steps; a step is a do-after that applies data driven effects.
///     The session owns the progress, while physical surgical states live on
///     <see cref="MedicalPartComponent.SurgeryState"/>. Everything the client sends is validated
///     again here: the patient, the part, the states, the held tool and the distance.
/// </remarks>
public sealed partial class SurgerySystem : EntitySystem
{
    [Dependency] private Anatomy.AnatomySystem _anatomy = default!;
    [Dependency] private Anatomy.AnatomyDamageSystem _anatomyDamage = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private BloodSplatSystem _splats = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StackSystem _stack = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalAnatomyComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<VGSurgeryToolComponent, AfterInteractEvent>(OnToolUsedOnPatient);
        SubscribeLocalEvent<MedicalAnatomyComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryPerformMessage>(OnPerform);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryDoAfterEvent>(OnStepDoAfter);

        _anatomy.PartSevered += OnPartSevered;
        _anatomy.PartAttached += OnPartAttached;

        // The surgery window must stop offering a step as soon as the surgeon's hands change.
        SubscribeLocalEvent<HandsComponent, DidEquipHandEvent>(OnHandsChanged);
        SubscribeLocalEvent<HandsComponent, DidUnequipHandEvent>(OnHandsChanged);
        SubscribeLocalEvent<ItemComponent, HandSelectedEvent>(OnItemSelected);
        SubscribeLocalEvent<ItemComponent, HandDeselectedEvent>(OnItemDeselected);

        // An active surgery do-after must be cancelled if the patient puts on or strips clothing
        // while the surgeon is mid-operation. The validate-time check covers the start and end of
        // the do-after; this hook closes the gap in between.
        SubscribeLocalEvent<InventoryComponent, DidEquipEvent>(OnInventoryChanged);
        SubscribeLocalEvent<InventoryComponent, DidUnequipEvent>(OnInventoryChanged);
    }

    private void OnHandsChanged(Entity<HandsComponent> ent, ref DidEquipHandEvent args)
    {
        RefreshUisForUser(args.User);
    }

    private void OnHandsChanged(Entity<HandsComponent> ent, ref DidUnequipHandEvent args)
    {
        RefreshUisForUser(args.User);
    }

    private void OnItemSelected(Entity<ItemComponent> ent, ref HandSelectedEvent args)
    {
        RefreshUisForUser(args.User);
    }

    private void OnItemDeselected(Entity<ItemComponent> ent, ref HandDeselectedEvent args)
    {
        RefreshUisForUser(args.User);
    }

    /// <summary>
    ///     Cancel any surgery do-after that targets the equipping equip target. The do-after is
    ///     cancelled only when the slot being filled actually blocks the step, mirroring the same
    ///     slot check that <see cref="ValidateStep"/> uses. Stripping an item only opens the
    ///     operative site; it never makes a step harder to perform, so <see cref="DidUnequipEvent"/>
    ///     is a no-op here.
    /// </summary>
    private void OnInventoryChanged(Entity<InventoryComponent> ent, ref DidEquipEvent args)
    {
        AbortBlockingSurgeryDoAfters(ent.Owner, args.SlotFlags);
    }

    /// <summary>
    ///     Stripping never cancels an active surgery do-after; the operative site becomes more
    ///     accessible. The handler exists so the subscription fires uniformly with equips and
    ///     any future logic only has to be added once.
    /// </summary>
    private void OnInventoryChanged(Entity<InventoryComponent> ent, ref DidUnequipEvent args)
    {
    }

    /// <summary>
    ///     Iterate the do-afters owned by everyone and cancel any whose
    ///     <see cref="SurgeryDoAfterEvent"/> step and part declare a slot overlap with the changed
    ///     flags. Iterating every surgeon is fine because the do-after count is small and the
    ///     check is per-do-after, not per-entity.
    /// </summary>
    private void AbortBlockingSurgeryDoAfters(EntityUid body, SlotFlags flags)
    {
        if (flags == SlotFlags.NONE)
            return;

        var query = EntityQueryEnumerator<DoAfterComponent>();
        while (query.MoveNext(out var surgeon, out var comp))
        {
            foreach (var doAfter in comp.DoAfters.Values)
            {
                if (doAfter.Cancelled || doAfter.Completed)
                    continue;

                if (doAfter.Args.Event is not SurgeryDoAfterEvent surgeryEvent)
                    continue;

                if (doAfter.Args.Target != body)
                    continue;

                if (!_proto.TryIndex<AnatomyPartPrototype>(surgeryEvent.Part, out var part)
                    || !_proto.TryIndex<SurgeryProcedurePrototype>(surgeryEvent.Procedure, out var procedure)
                    || surgeryEvent.StepIndex < 0
                    || surgeryEvent.StepIndex >= procedure.Steps.Count
                    || !_proto.TryIndex(procedure.Steps[surgeryEvent.StepIndex], out var step))
                    continue;

                var required = step.RequiredUncoveredSlots | part.RequiredUncoveredSlots;
                if (required == SlotFlags.NONE)
                    continue;

                if ((flags & required) == 0)
                    continue;

                _doAfter.Cancel(doAfter.Id);
            }
        }
    }

    private void RefreshUisForUser(EntityUid user)
    {
        var query = EntityQueryEnumerator<MedicalAnatomyComponent>();
        while (query.MoveNext(out var body, out _))
        {
            if (_ui.IsUiOpen(body, SurgeryUiKey.Key, user))
                SendState(body, user);
        }
    }

    private void OnToolUsedOnPatient(Entity<VGSurgeryToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !ent.Comp.OpensSurgeryWindow
            || !args.CanReach || args.Target is not { } target || !HasComp<MedicalAnatomyComponent>(target))
            return;

        if (!_anatomy.EnsureAnatomy(target, out _) || !_interaction.InRangeUnobstructed(args.User, target, popup: true))
            return;

        _ui.TryOpenUi(target, SurgeryUiKey.Key, args.User);
        args.Handled = true;
    }

    private void OnGetVerbs(Entity<MedicalAnatomyComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        EntityUid? used = args.Using;
        if (used == null || !HasComp<VGSurgeryToolComponent>(used))
        {
            if (_hands.TryGetActiveItem(args.User, out var held) && HasComp<VGSurgeryToolComponent>(held))
                used = held;
            else if (!IsPatientLying(ent.Owner))
                return;
        }

        if (!_anatomy.EnsureAnatomy(ent, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("vg-surgery-verb"),
            Icon = new SpriteSpecifier.EntityPrototype(new EntProtoId("Scalpel")),
            Act = () =>
            {
                if (!_interaction.InRangeUnobstructed(user, ent.Owner, popup: true))
                    return;

                _ui.TryOpenUi(ent.Owner, SurgeryUiKey.Key, user);
            },
        });
    }

    private void OnUiOpened(Entity<MedicalAnatomyComponent> ent, ref BoundUIOpenedEvent args)
    {
        SendState(ent, args.Actor);
    }

    private void OnPartSevered(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!TryComp<MedicalAnatomyComponent>(body, out var anatomy))
            return;

        RefreshOpenUis((body, anatomy));
    }

    private void OnPartAttached(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (TryComp<MedicalAnatomyComponent>(body, out var anatomy))
            RefreshOpenUis((body, anatomy));
    }

    private void OnPerform(Entity<MedicalAnatomyComponent> ent, ref SurgeryPerformMessage args)
    {
        var user = args.Actor;
        if (!Exists(user) || !_anatomy.EnsureAnatomy(ent, out _))
            return;

        if (!_ui.IsUiOpen(ent.Owner, SurgeryUiKey.Key, user))
            return;

        if (!_proto.TryIndex<AnatomyPartPrototype>(args.Part, out var part)
            || !_proto.TryIndex<SurgeryProcedurePrototype>(args.Procedure, out var procedure)
            || args.StepIndex < 0
            || args.StepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[args.StepIndex], out var step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        var failure = ValidateStep(ent, part, procedure, args.StepIndex, user, out _, out var tool);
        if (failure != SurgeryFailure.None)
        {
            _popup.PopupEntity(Loc.GetString(SurgeryFailureHelper.GetMessage(failure)), ent, user);
            return;
        }

        if (!TryStartStepDoAfter(ent, user, args.Part, args.Procedure, args.StepIndex, step, tool))
            return;

        _popup.PopupEntity(Loc.GetString("vg-surgery-start", ("step", Loc.GetString(step.Name))), ent, user);
    }

    /// <summary>
    ///     The single authority on whether a step may run now. It is used by the UI state builder,
    ///     the do-after start and the do-after completion, so all three can never disagree about
    ///     the physical state, the step order, the tool or the held limb/organ.
    /// </summary>
    private SurgeryFailure ValidateStep(
        EntityUid body,
        AnatomyPartPrototype part,
        SurgeryProcedurePrototype procedure,
        int stepIndex,
        EntityUid user,
        out EntityUid? organ,
        out EntityUid tool)
    {
        organ = null;
        tool = default;

        if (!_blocker.CanInteract(user, body))
            return SurgeryFailure.CannotInteract;

        if (!_interaction.InRangeUnobstructed(user, body))
            return SurgeryFailure.TooFar;

        if (!IsPatientLying(body))
            return SurgeryFailure.NeedLying;

        if (stepIndex < 0
            || stepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[stepIndex], out var step))
            return SurgeryFailure.Invalid;

        if (!ProcedureAnatomyAllowed(body, part, procedure, out organ))
            return SurgeryFailure.Unavailable;

        if (organ is not { } organUid
            || !TryComp<MedicalPartComponent>(organUid, out var partComp))
            return SurgeryFailure.Unavailable;

        if (!StatesValid(partComp, step))
            return SurgeryFailure.WrongStep;

        // The combined step and body-part slot flags declare which inventory slots must be empty.
        // Anything worn in those slots (a hardsuit, jumpsuit, gloves, mask, helmet, shoes) blocks
        // the step, just like the old VG and SS13 surgery checks.
        if (!OperativeAreaUncovered(body, part, step))
            return SurgeryFailure.NeedUncover;

        if (step.Repeatable && !StepStillNeeded(body, part, step))
            return SurgeryFailure.NotNeeded;

        // The requested step must be exactly the next physical step. A client cannot skip ahead
        // just because a later step's state flags happen to be satisfied.
        if (GetNextStep(partComp, procedure, body, part) != stepIndex)
            return SurgeryFailure.WrongStep;

        if (procedure.RequiresHeldOrgan
            && (procedure.OrganCategory is not { } category
                || !TryGetHeldOrganOfCategory(user, category, out _)))
            return SurgeryFailure.NeedOrgan;

        return ResolveStepTool(body, user, step, out tool);
    }

    /// <summary>
    ///     Checks the anatomical conditions of a procedure. Dynamic conditions (a held organ or a
    ///     held limb) are checked per step so the window can still list the procedure and explain
    ///     what the surgeon must pick up.
    /// </summary>
    private bool ProcedureAnatomyAllowed(
        EntityUid body,
        AnatomyPartPrototype part,
        SurgeryProcedurePrototype procedure,
        out EntityUid? organ)
    {
        organ = null;

        if (procedure.TargetParts.Count > 0 && !procedure.TargetParts.Contains(part.ID))
            return false;

        var attached = _anatomy.TryGetPart(body, part.ID, out var organUid);
        if (attached)
        {
            if (procedure.RequiresSevered)
                return false;

            organ = organUid;
        }
        else
        {
            if (!procedure.RequiresSevered || procedure.RequiresAttached)
                return false;

            // A human cannot have a tail attached just because the surgeon holds one.
            if (!_anatomy.IsPartSupported(body, part.ID))
                return false;
        }

        if (procedure.RequiresFractured
            && (organ is not { } fracturedOrgan
                || !TryComp<MedicalPartComponent>(fracturedOrgan, out var fracturedPart)
                || !fracturedPart.Fractured))
            return false;

        if (procedure.RequiresDamaged
            && (organ is not { } damagedOrgan
                || !TryComp<MedicalPartComponent>(damagedOrgan, out var damagedPart)
                || damagedPart.Damage.GetTotal() <= 0))
            return false;

        if (procedure.RequiresBleeding
            && (organ is not { } bleedingOrgan
                || !TryComp<MedicalPartComponent>(bleedingOrgan, out var bleedingPart)
                || bleedingPart.BleedRate <= 0f
                || bleedingPart.BleedSuppressed))
            return false;

        if (procedure.RequiresAnyPartDamaged && !AnyPartDamaged(body))
            return false;

        if (procedure.RequiredDamageGroup is { } requiredGroup)
        {
            if (procedure.RequiresAnyPartDamaged)
            {
                if (!AnyPartHasDamageGroup(body, requiredGroup))
                    return false;
            }
            else if (organ is not { } groupOrgan
                     || !TryComp<MedicalPartComponent>(groupOrgan, out var groupPart)
                     || !PartHasDamageGroup(groupPart, requiredGroup))
            {
                return false;
            }
        }

        if (procedure.AttachPart is { } attachId)
        {
            if (!_anatomy.IsPartSupported(body, attachId))
                return false;

            var attachProto = _proto.Index(attachId);
            if (attachProto.Parent is { } parent && parent != part.ID)
                return false;

            // Once the limb is back, keep the attach procedure available only for its
            // remaining steps (notably the final close). Hiding it immediately makes that
            // closing step unreachable because the held limb is already gone.
            if (_anatomy.TryGetPart(body, attachId, out _))
            {
                var attachStep = FindAttachStep(procedure);
                if (organ is not { } targetOrgan
                    || !TryComp<MedicalPartComponent>(targetOrgan, out var targetPart)
                    || attachStep < 0
                    || GetNextStep(targetPart, procedure, body, _proto.Index<AnatomyPartPrototype>(part.ID)) <= attachStep)
                    return false;
            }
        }

        if (procedure.OrganCategory is { } category && procedure.RequiresOrganPresent)
        {
            if (!_anatomy.TryGetOrganInPart(body, part.ID, category, out _))
                return false;
        }

        return true;
    }

    private bool StatesValid(MedicalPartComponent part, SurgeryStepPrototype step)
    {
        if (step.RequiredStates != SurgeryStateFlags.None
            && (part.SurgeryState & step.RequiredStates) != step.RequiredStates)
            return false;

        if (step.BlockedStates != SurgeryStateFlags.None
            && (part.SurgeryState & step.BlockedStates) != 0)
            return false;

        return true;
    }

    /// <summary>
    ///     Returns true when every inventory slot flagged by the step and the body part is empty.
    ///     The check mirrors the clothing coverage rules from old VG and SS13: an item that maps
    ///     to any of the required slot flags blocks surgery on that part. A step with no flags
    ///     declared is always reachable.
    /// </summary>
    private bool OperativeAreaUncovered(EntityUid body, AnatomyPartPrototype part, SurgeryStepPrototype step)
    {
        var required = step.RequiredUncoveredSlots | part.RequiredUncoveredSlots;
        if (required == SlotFlags.NONE)
            return true;

        if (!TryComp<InventoryComponent>(body, out _))
            return true;

        var enumerator = _inventory.GetSlotEnumerator(body, required);
        while (enumerator.MoveNext(out var container))
        {
            if (container.ContainedEntity is not null)
                return false;
        }

        return true;
    }

    private void OnStepDoAfter(Entity<MedicalAnatomyComponent> ent, ref SurgeryDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        var user = args.User;
        if (!Exists(user) || !_anatomy.EnsureAnatomy(ent, out var anatomy))
            return;

        if (!_proto.TryIndex<AnatomyPartPrototype>(args.Part, out var part)
            || !_proto.TryIndex<SurgeryProcedurePrototype>(args.Procedure, out var procedure)
            || args.StepIndex < 0
            || args.StepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[args.StepIndex], out var step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        var failure = ValidateStep(ent, part, procedure, args.StepIndex, user, out var organ, out var tool);
        if (failure != SurgeryFailure.None)
        {
            _popup.PopupEntity(Loc.GetString(SurgeryFailureHelper.GetMessage(failure)), ent, user);
            UpdateUi(ent, user);
            return;
        }

        if (args.Used != tool || !_hands.IsHolding(user, args.Used))
        {
            _popup.PopupEntity(Loc.GetString(SurgeryFailureHelper.GetMessage(SurgeryFailure.NeedTool)), ent, user);
            UpdateUi(ent, user);
            return;
        }

        args.Handled = true;

        ApplyEffects(ent, anatomy, part, step, organ, user, args.Used);
        ApplySurgeryConsequences(ent, part, user);

        if (args.Used is { } usedTool
            && TryComp<VGSurgeryToolComponent>(usedTool, out var usedToolComp)
            && usedToolComp.EndSound is { } endSound)
            _audio.PlayPvs(endSound, ent);

        ConsumeToolUse(args.Used);

        _popup.PopupEntity(Loc.GetString("vg-surgery-step-done", ("step", Loc.GetString(step.Name))), ent, user);

        if (step.Repeatable)
        {
            var repeatFailure = ValidateStep(ent, part, procedure, args.StepIndex, user, out _, out var repeatTool);
            if (repeatFailure == SurgeryFailure.None
                && TryStartStepDoAfter(ent, user, args.Part, args.Procedure, args.StepIndex, step, repeatTool))
                return;
        }

        UpdateUi(ent, user);
    }

    private SurgeryFailure ResolveStepTool(EntityUid body, EntityUid user, SurgeryStepPrototype step, out EntityUid tool)
    {
        tool = default;

        if (step.Tool is { } requiredTool)
        {
            if (!_hands.TryGetActiveItem(user, out var held)
                || held is not { } heldUid
                || !TryComp<VGSurgeryToolComponent>(heldUid, out var toolComp)
                || toolComp.Kind != requiredTool)
                return SurgeryFailure.NeedTool;

            var usability = CheckToolUsable(heldUid, toolComp);
            if (usability != SurgeryFailure.None)
                return usability;

            tool = heldUid;
            return SurgeryFailure.None;
        }

        if (TryGetAttachPart(step, out var attachPart))
            return FindHeldLimb(body, user, attachPart, out tool);

        // A step without an explicit tool still needs a surgical instrument unless it attaches
        // a limb (where the limb itself is the item being used).
        if (!_hands.TryGetActiveItem(user, out var active)
            || active is not { } activeUid
            || !TryComp<VGSurgeryToolComponent>(activeUid, out var activeTool))
            return SurgeryFailure.NeedTool;

        var activeUsability = CheckToolUsable(activeUid, activeTool);
        if (activeUsability != SurgeryFailure.None)
            return activeUsability;

        tool = activeUid;
        return SurgeryFailure.None;
    }

    private SurgeryFailure CheckToolUsable(EntityUid tool, VGSurgeryToolComponent toolComp)
    {
        if (toolComp.ConsumeStack <= 0)
            return SurgeryFailure.None;

        if (!TryComp<StackComponent>(tool, out var stack)
            || _stack.GetCount((tool, stack)) < toolComp.ConsumeStack)
            return SurgeryFailure.ToolEmpty;

        return SurgeryFailure.None;
    }

    private bool TryGetAttachPart(SurgeryStepPrototype step, out ProtoId<AnatomyPartPrototype> attachPart)
    {
        foreach (var effectId in step.Effects)
        {
            if (_proto.TryIndex(effectId, out var effect)
                && effect.Kind == SurgeryEffectKind.AttachLimb
                && effect.AttachPart is { } id)
            {
                attachPart = id;
                return true;
            }
        }

        attachPart = default;
        return false;
    }

    private int FindAttachStep(SurgeryProcedurePrototype procedure)
    {
        for (var i = 0; i < procedure.Steps.Count; i++)
        {
            if (_proto.TryIndex(procedure.Steps[i], out SurgeryStepPrototype? step)
                && TryGetAttachPart(step, out _))
                return i;
        }

        return -1;
    }

    private SurgeryFailure FindHeldLimb(
        EntityUid body,
        EntityUid user,
        ProtoId<AnatomyPartPrototype> attachId,
        out EntityUid limb)
    {
        limb = default;
        var sawCandidate = false;
        _hands.TryGetActiveItem(user, out var active);
        if (active is { } activeUid)
        {
            if (IsCompatibleLimb(body, activeUid, attachId, out var failure))
            {
                limb = activeUid;
                return SurgeryFailure.None;
            }

            if (failure == SurgeryFailure.WrongLimb)
                sawCandidate = true;
        }

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (held == active)
                continue;

            if (IsCompatibleLimb(body, held, attachId, out var failure))
            {
                limb = held;
                return SurgeryFailure.None;
            }

            if (failure == SurgeryFailure.WrongLimb)
                sawCandidate = true;
        }

        return sawCandidate ? SurgeryFailure.WrongLimb : SurgeryFailure.NeedLimb;
    }

    private bool IsCompatibleLimb(EntityUid body, EntityUid item, ProtoId<AnatomyPartPrototype> attachId, out SurgeryFailure failure)
    {
        failure = SurgeryFailure.NeedLimb;

        if (!TryComp<MedicalPartComponent>(item, out var part))
            return false;

        if (part.Part != attachId)
        {
            failure = SurgeryFailure.WrongLimb;
            return false;
        }

        if (_anatomy.CanAttachPart(body, item, part) != AttachPartFailure.None)
        {
            failure = SurgeryFailure.WrongLimb;
            return false;
        }

        failure = SurgeryFailure.None;
        return true;
    }

    private bool TryStartStepDoAfter(
        Entity<MedicalAnatomyComponent> ent,
        EntityUid user,
        string partId,
        string procedureId,
        int stepIndex,
        SurgeryStepPrototype step,
        EntityUid tool)
    {
        var speed = TryComp<VGSurgeryToolComponent>(tool, out var toolSpeed) ? toolSpeed.Speed : 1f;
        var duration = TimeSpan.FromSeconds(step.Duration * Math.Max(0.1f, speed));

        // A compatible limb held in the off-hand is still a valid surgical item. Keep the do-after
        // hand checks enabled only when the item is the active-hand item, and revalidate the hand
        // contents at completion in OnStepDoAfter.
        var needHand = _hands.GetActiveItem(user) == tool;

        var doAfter = new DoAfterArgs(EntityManager, user, duration,
            new SurgeryDoAfterEvent
            {
                Part = partId,
                Procedure = procedureId,
                StepIndex = stepIndex,
            }, ent, target: ent, used: tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = needHand,
            DistanceThreshold = 2f,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = true,
        };

        if (TryComp<VGSurgeryToolComponent>(tool, out var toolComp) && toolComp.StartSound is { } startSound)
            _audio.PlayPvs(startSound, ent);

        return _doAfter.TryStartDoAfter(doAfter);
    }

    private void ConsumeToolUse(EntityUid? tool)
    {
        if (tool is not { } used
            || !TryComp<VGSurgeryToolComponent>(used, out var toolComp)
            || toolComp.ConsumeStack <= 0
            || !TryComp<StackComponent>(used, out var stack))
            return;

        _stack.TryUse((used, stack), toolComp.ConsumeStack);
    }

    private void ApplyEffects(
        Entity<MedicalAnatomyComponent> ent,
        MedicalAnatomyComponent anatomy,
        AnatomyPartPrototype part,
        SurgeryStepPrototype step,
        EntityUid? organ,
        EntityUid user,
        EntityUid? tool)
    {
        foreach (var effectId in step.Effects)
        {
            if (!_proto.TryIndex(effectId, out var effect))
                continue;

            if (!_anatomy.TryGetPart(ent, part.ID, out var currentOrgan))
                currentOrgan = default;

            MedicalPartComponent? partComp = null;
            if (currentOrgan != default)
                TryComp(currentOrgan, out partComp);

            var hasOrgan = partComp != null;

            switch (effect.Kind)
            {
                case SurgeryEffectKind.SetStates:
                    if (!hasOrgan)
                        break;
                    partComp!.SurgeryState |= effect.AddStates;
                    partComp.SurgeryState &= ~effect.RemoveStates;
                    Dirty(currentOrgan, partComp);
                    break;

                case SurgeryEffectKind.StopBleeding:
                    if (effect.AllParts)
                    {
                        foreach (var (_, partOrgan, partState) in _anatomy.EnumerateParts(ent))
                        {
                            partState.BleedRate = 0f;
                            partState.BleedSuppressed = true;
                            Dirty(partOrgan, partState);
                        }

                        break;
                    }

                    if (!hasOrgan)
                        break;

                    partComp!.BleedRate = 0f;
                    partComp.BleedSuppressed = true;
                    Dirty(currentOrgan, partComp);
                    break;

                case SurgeryEffectKind.TendWounds:
                    if (effect.Damage.Empty)
                        break;

                    if (effect.AllParts)
                        _anatomyDamage.TryHealAllParts(ent, effect.Damage);
                    else
                        _anatomyDamage.TryChangePartDamage(ent, part.ID, effect.Damage, user);
                    break;

                case SurgeryEffectKind.Damage:
                    if (!effect.Damage.Empty)
                        _anatomyDamage.TryChangePartDamage(ent, part.ID, effect.Damage, user);
                    break;

                case SurgeryEffectKind.SeverPart:
                    if (hasOrgan)
                        _anatomy.SeverPart(ent, currentOrgan, anatomy, partComp!);
                    break;

                case SurgeryEffectKind.Bleed:
                    if (hasOrgan)
                    {
                        partComp!.BleedRate += effect.BleedAmount;
                        partComp.BleedSuppressed = false;
                        Dirty(currentOrgan, partComp);
                    }

                    if (effect.BleedAmount > 0f)
                        _splats.TrySplatter(ent, Math.Max(1f, effect.BleedAmount / 2f), user);

                    if (tool is { } usedTool)
                        _splats.TryContaminateItem(ent, usedTool);

                    if (effect.BleedAmount >= 4f)
                        _splats.SpillBloodAt(ent, effect.BleedAmount);

                    break;

                case SurgeryEffectKind.BloodLoss:
                    if (effect.BleedAmount > 0f && TryComp<BloodstreamComponent>(ent, out var patientBlood))
                        _bloodstream.TryBleedOut((ent.Owner, patientBlood), FixedPoint2.New(effect.BleedAmount));

                    break;

                case SurgeryEffectKind.SetFracture:
                    _anatomy.TryClearFracture(ent, part.ID);
                    break;

                case SurgeryEffectKind.RemoveOrgan:
                    if (effect.Organ is { } removedCategory)
                    {
                        _anatomy.TryRemoveOrgan(ent, part.ID, removedCategory, out var removed);
                        _splats.TrySplatter(ent, 2f, user);
                        if (removed != default)
                            _splats.TryContaminateItem(ent, removed);
                    }

                    break;

                case SurgeryEffectKind.InsertOrgan:
                    if (effect.Organ is { } insertedCategory
                        && TryGetHeldOrganOfCategory(user, insertedCategory, out var heldOrgan))
                    {
                        // The container insertion moves the organ out of the hand by itself. If the
                        // insertion fails the organ stays in the surgeon's hand, never on the floor.
                        if (!_anatomy.TryInsertOrgan(ent, part.ID, heldOrgan))
                            _popup.PopupEntity(Loc.GetString("vg-surgery-insert-failed"), ent, user);
                    }

                    break;

                case SurgeryEffectKind.AttachLimb:
                    if (effect.AttachPart is { } attachId)
                    {
                        EntityUid limb;
                        MedicalPartComponent? heldPart;

                        if (tool is { } usedLimb
                            && TryComp<MedicalPartComponent>(usedLimb, out var usedPart)
                            && usedPart.Part == attachId)
                        {
                            limb = usedLimb;
                            heldPart = usedPart;
                        }
                        else if (FindHeldLimb(ent, user, attachId, out var foundLimb) == SurgeryFailure.None
                                 && TryComp<MedicalPartComponent>(foundLimb, out var foundPart))
                        {
                            limb = foundLimb;
                            heldPart = foundPart;
                        }
                        else
                        {
                            _popup.PopupEntity(Loc.GetString("vg-surgery-need-part"), ent, user);
                            break;
                        }

                        var attachResult = _anatomy.TryAttachPart(ent, limb, anatomy, heldPart, out _);
                        if (attachResult == AttachPartFailure.None)
                        {
                            _popup.PopupEntity(Loc.GetString("vg-surgery-attached",
                                ("part", Loc.GetString($"vg-anatomy-part-{attachId.Id.ToLowerInvariant()}"))), ent, user);
                        }
                        else
                        {
                            _popup.PopupEntity(Loc.GetString("vg-surgery-wrong-part"), ent, user);
                        }
                    }
                    break;

            }
        }
    }

    private bool IsAnesthetized(EntityUid patient)
    {
        return HasComp<SleepingComponent>(patient)
               || HasComp<ForcedSleepingStatusEffectComponent>(patient)
               || _mobState.IsIncapacitated(patient);
    }

    private void ApplySurgeryConsequences(Entity<MedicalAnatomyComponent> ent, AnatomyPartPrototype part, EntityUid user)
    {
        if (!IsAnesthetized(ent.Owner))
        {
            _chat.TryEmoteWithChat(ent.Owner, "Scream", ignoreActionBlocker: true);
            _popup.PopupEntity(Loc.GetString("vg-surgery-awake"), ent, user);
        }

        var hasGloves = _inventory.TryGetSlotEntity(user, "gloves", out _);
        var hasMask = _inventory.TryGetSlotEntity(user, "mask", out _);
        if (hasGloves && hasMask)
            return;

        var toxin = FixedPoint2.New((hasGloves ? 0 : 1) + (hasMask ? 0 : 1));
        var toxinType = new ProtoId<DamageTypePrototype>("Poison");
        var damage = new DamageSpecifier(_proto.Index(toxinType), toxin);
        _damageable.TryChangeDamage(ent.Owner, damage, ignoreResistances: true, origin: user);
        _popup.PopupEntity(Loc.GetString("vg-surgery-unsterile"), ent, user);

        if (_anatomy.TryGetPart(ent.Owner, part.ID, out var organ) && TryComp<MedicalPartComponent>(organ, out var partComp))
        {
            partComp.BleedRate += 0.5f;
            Dirty(organ, partComp);
        }
    }

    private bool TryGetHeldOrganOfCategory(EntityUid user, ProtoId<OrganCategoryPrototype> category, out EntityUid organ)
    {
        organ = default;

        // The active hand wins, but the item may be held in the other hand (for example while a
        // hemostat is active). Both hands are therefore considered.
        if (_hands.TryGetActiveItem(user, out var held) && held is { } activeUid
            && IsOrganOfCategory(activeUid, category))
        {
            organ = activeUid;
            return true;
        }

        foreach (var handItem in _hands.EnumerateHeld(user))
        {
            if (handItem == held)
                continue;

            if (IsOrganOfCategory(handItem, category))
            {
                organ = handItem;
                return true;
            }
        }

        return false;
    }

    private bool IsOrganOfCategory(EntityUid item, ProtoId<OrganCategoryPrototype> category)
    {
        return TryComp<OrganComponent>(item, out var organComp) && organComp.Category == category;
    }

    private bool IsPatientLying(EntityUid body)
    {
        if (TryComp<BuckleComponent>(body, out var buckle) && buckle.Buckled)
            return true;

        return !TryComp<StandingStateComponent>(body, out _) || _standing.IsDown(body);
    }

    private bool PartHasDamageGroup(MedicalPartComponent part, ProtoId<DamageGroupPrototype> groupId)
    {
        if (!_proto.TryIndex(groupId, out DamageGroupPrototype? group))
            return false;

        foreach (var type in group.DamageTypes)
        {
            if (part.Damage.DamageDict.GetValueOrDefault(type) > 0)
                return true;
        }

        return false;
    }

    private bool AnyPartHasDamageGroup(EntityUid body, ProtoId<DamageGroupPrototype> groupId)
    {
        foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
        {
            if (PartHasDamageGroup(part, groupId))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     True while a repeatable step still has a healing effect with work left to do.
    /// </summary>
    private bool StepStillNeeded(EntityUid body, AnatomyPartPrototype partProto, SurgeryStepPrototype step)
    {
        var hasTend = false;

        foreach (var effectId in step.Effects)
        {
            if (!_proto.TryIndex(effectId, out var effect) || effect.Kind != SurgeryEffectKind.TendWounds)
                continue;

            hasTend = true;

            if (effect.AllParts)
            {
                foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
                {
                    if (HasTendableDamage(part.Damage, effect.Damage))
                        return true;
                }
            }
            else if (_anatomy.TryGetPart(body, partProto.ID, out var organ)
                     && TryComp<MedicalPartComponent>(organ, out var part)
                     && HasTendableDamage(part.Damage, effect.Damage))
            {
                return true;
            }
        }

        return !hasTend;
    }

    private static bool HasTendableDamage(DamageSpecifier damage, DamageSpecifier heal)
    {
        foreach (var (type, value) in heal.DamageDict)
        {
            if (value < 0 && damage.DamageDict.GetValueOrDefault(type) > 0)
                return true;
        }

        return false;
    }

    private bool AnyPartDamaged(EntityUid body)
    {
        foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
        {
            if (part.Damage.GetTotal() > 0)
                return true;
        }

        return false;
    }

    public int GetNextStep(MedicalPartComponent part, SurgeryProcedurePrototype procedure)
    {
        return GetNextStep(part, procedure, default, _proto.Index(part.Part));
    }

    public int GetNextStep(MedicalPartComponent part, SurgeryProcedurePrototype procedure, EntityUid body, AnatomyPartPrototype partProto)
    {
        for (var i = 0; i < procedure.Steps.Count; i++)
        {
            if (!_proto.TryIndex(procedure.Steps[i], out var step) || !StatesValid(part, step))
                continue;

            // The limb itself is inserted by the attach step. Once it is back, that step is
            // already complete even though its required states (an open incision) still hold;
            // skipping it lets the procedure advance to its final closing step.
            if (TryGetAttachPart(step, out var attachPart)
                && body != default
                && _anatomy.TryGetPart(body, attachPart, out _))
                continue;

            if (step.Repeatable && !StepStillNeeded(body, partProto, step))
                continue;

            return i;
        }

        return -1;
    }

    private List<SurgeryPartEntry> BuildState(EntityUid body, EntityUid user)
    {
        var parts = new List<SurgeryPartEntry>();

        if (!_anatomy.EnsureAnatomy(body, out _))
            return parts;

        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>().OrderBy(p => p.ID))
        {
            var present = _anatomy.TryGetPart(body, part.ID, out var organ);
            if (!present && !_anatomy.IsPartSupported(body, part.ID))
                continue;

            var health = 0f;
            var bleeding = false;
            MedicalPartComponent? partComp = null;
            if (present && TryComp(organ, out partComp))
            {
                health = partComp.MaxIntegrity > 0f ? partComp.Integrity / partComp.MaxIntegrity : 0f;
                bleeding = partComp.BleedRate > 0f && !partComp.BleedSuppressed;
            }

            var procedures = new List<SurgeryProcedureEntry>();
            if (present && partComp != null)
            {
                foreach (var procedure in _proto.EnumeratePrototypes<SurgeryProcedurePrototype>().OrderBy(p => p.Priority))
                {
                    if (procedure.TargetParts.Count > 0 && !procedure.TargetParts.Contains(part.ID))
                        continue;

                    if (!ProcedureAnatomyAllowed(body, part, procedure, out _))
                        continue;

                    var next = GetNextStep(partComp, procedure, body, part);
                    if (next < 0)
                        continue;

                    var failure = ValidateStep(body, part, procedure, next, user, out _, out _);
                    procedures.Add(new SurgeryProcedureEntry(procedure.ID, next, failure == SurgeryFailure.None, failure));
                }
            }

            if (procedures.Count == 0)
                continue;

            parts.Add(new SurgeryPartEntry(part.ID, present, !present, health, bleeding,
                _anatomy.GetDollState(body, part.ID), part.DollLayer, part.ExtraDollStates, procedures,
                partComp?.SurgeryState ?? SurgeryStateFlags.None, partComp?.Fractured ?? false));
        }

        return parts;
    }

    private void SendState(EntityUid body, EntityUid user)
    {
        _ui.SetUiState(body, SurgeryUiKey.Key, new SurgeryBuiState(BuildState(body, user), IsAnesthetized(body)));
    }

    private void UpdateUi(EntityUid body, EntityUid user)
    {
        if (!_ui.IsUiOpen(body, SurgeryUiKey.Key, user))
            return;

        SendState(body, user);
    }

    private void RefreshOpenUis(Entity<MedicalAnatomyComponent> ent)
    {
        if (!HasComp<UserInterfaceComponent>(ent))
            return;

        foreach (var actor in _ui.GetActors((ent.Owner, (UserInterfaceComponent?) null), SurgeryUiKey.Key))
            SendState(ent, actor);
    }
}
